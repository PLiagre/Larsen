using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Larsen.Tests
{
    // La veilleuse de la halte et son feu, sur la scène d'essai de la run : le héros joue la première série, entre dans la
    // halte, va devant les objets de l'étal, repart, puis passe la porte ou relance.
    //   - À l'image où la run entre dans la halte, le feu est à `reculDuFeu` derrière le milieu de l'étal, vers les portes, et
    //     la veilleuse à `ecartDeLaVeilleuse` de lui, à gauche pour qui regarde les portes ; ni l'un ni l'autre n'a de
    //     collision ; le feu porte sa lumière et n'a pas d'ombre portée. Avant la halte, rien ; la porte passée et la relance
    //     ne laissent rien d'allumé.
    //   - Le héros à sa place de départ est hors de portée : elle regarde son feu. À portée de chaque place de l'étal, il est à
    //     moins de `distanceDuRegard` d'elle, et elle lui fait face en moins d'une seconde d'horloge audio ; reparti, elle
    //     revient vers le feu. Combat suspendu, elle ne tourne pas et son repos n'avance pas.
    //   - Les feux de la halte et celui de l'étal tiennent dans les lumières qu'un objet reçoit ; au sol, le feu et la
    //     veilleuse ne coupent ni le plateau ni les places du décor de la halte.
    //   - Sans corps de la veilleuse, la halte le dit en erreur au journal, sans veilleuse, et l'étal reste jouable.
    public class VeilleuseDeLaHalteTests : RunEnSceneEnEssai
    {
        const float TOLERANCE_M = 1e-3f;
        // L'écart, en degrés, en deçà duquel elle fait face à ce qu'elle regarde.
        const float TOLERANCE_DU_REGARD = 1f;
        // Devant un objet, le héros est à `rayonDuButin` moins ce pas de sa place, venu de sa place de départ.
        const float PAS_DANS_LE_RAYON = 0.3f;

        // La première série jouée, puis la halte, et une image ; le héros à sa place de départ.
        void AllerALaHalte()
        {
            AllerJusquALaPorteDeLaHalte();
            Assert.That(marchand.FeuVisible || marchand.VeilleuseVisible, Is.False, "la veilleuse ou son feu se montrent avant la halte");
            EntrerDansLaHalte();
            Image(atteint + PAS);
            Assert.That(marchand.Pose, Is.True, "l'étal ne se montre pas à la halte : le test ne prouve rien");
            controle.Placer(run.PlaceDeDepart + Vector3.up);
            Physics.SyncTransforms();
        }

        // `images` images d'un quart de temps chacune.
        void Avancer(int images)
        {
            for (int i = 0; i < images; i++) Image(atteint + PAS);
        }

        // Les images d'un quart de temps qui tiennent en moins d'une seconde d'horloge audio.
        int ImagesEnMoinsDUneSeconde => (int)Math.Floor((1 - 1e-9) / (PAS * DureeDUnTemps));

        Vector3 VersLesPortes
        {
            get
            {
                var vers = (porte.transform.position + secondePorte.transform.position) / 2 - run.PlaceDeDepart;
                vers.y = 0;
                return vers.normalized;
            }
        }

        // L'écart, à plat, entre le regard du corps de la veilleuse et la direction de `cible`, en degrés.
        float EcartDuRegard(Vector3 cible)
        {
            var corps = marchand.Veilleuse.Corps.transform;
            var vers = cible - corps.position;
            vers.y = 0;
            var avant = corps.forward;
            avant.y = 0;
            return Vector3.Angle(avant, vers);
        }

        // Où se tient le héros devant la place `emplacement` de l'étal, à portée, venu de sa place de départ.
        Vector3 DevantLaPlace(string emplacement)
        {
            var ou = marchand.PositionDe(emplacement) - VersLesPortes * (reglagesDuButin.rayonDuButin - PAS_DANS_LE_RAYON);
            ou.y = run.PlaceDeDepart.y;
            return ou;
        }

        // Rouge d'abord : à l'entrée dans la halte, le feu et la veilleuse sont à leurs places, lues dans les réglages, sans
        // collision ; le feu porte la lumière d'un feu du décor à l'intensité des réglages de la run, plus faible, sans ombre
        // portée ; la veilleuse a son corps à squelette.
        [Test]
        public void ALEntreeDansLaHalteLeFeuEtLaVeilleuseSontASesPlacesSansCollision()
        {
            Assert.That(reglagesDeLaRun.reculDuFeu, Is.GreaterThan(0), "le feu n'a pas de recul : le test ne prouve rien");
            Assert.That(reglagesDeLaRun.ecartDeLaVeilleuse, Is.GreaterThan(0), "la veilleuse n'a pas d'écart : le test ne prouve rien");
            AllerALaHalte();
            Assert.That(marchand.FeuVisible, Is.True, "le feu ne se montre pas à la halte");
            Assert.That(marchand.VeilleuseVisible, Is.True, "la veilleuse ne se montre pas à la halte");

            var positions = marchand.Emplacements.Select(marchand.PositionDe).ToList();
            var milieu = positions.Aggregate(Vector3.zero, (a, b) => a + b) / positions.Count;
            var feu = milieu + VersLesPortes * reglagesDeLaRun.reculDuFeu;
            var aGauche = Vector3.Cross(VersLesPortes, Vector3.up);
            var place = feu + aGauche * reglagesDeLaRun.ecartDeLaVeilleuse;
            Assert.That(Vector3.Distance(marchand.Feu.transform.position, feu), Is.LessThan(TOLERANCE_M), "le feu n'est pas à son recul derrière le milieu de l'étal : " + marchand.Feu.transform.position + " au lieu de " + feu);
            Assert.That(Vector3.Distance(marchand.Veilleuse.transform.position, place), Is.LessThan(TOLERANCE_M), "la veilleuse n'est pas à son écart, à gauche du feu : " + marchand.Veilleuse.transform.position + " au lieu de " + place);
            Assert.That(Vector3.Distance(marchand.Veilleuse.Feu, feu), Is.LessThan(TOLERANCE_M), "la veilleuse ne regarde pas le feu posé");

            Assert.That(marchand.Feu.GetComponentsInChildren<Collider>(true), Is.Empty, "le feu a une collision");
            Assert.That(marchand.Veilleuse.GetComponentsInChildren<Collider>(true), Is.Empty, "la veilleuse a une collision");
            var rendusDuFeu = marchand.Feu.GetComponentsInChildren<Renderer>();
            Assert.That(rendusDuFeu, Is.Not.Empty, "le feu ne se dessine pas");
            Assert.That(rendusDuFeu.Select(r => r.shadowCastingMode), Is.All.EqualTo(ShadowCastingMode.Off), "le feu porte une ombre");
            var lumiere = marchand.LumiereDuFeu;
            Assert.That(lumiere != null && lumiere.enabled && lumiere.gameObject.activeInHierarchy, Is.True, "le feu n'éclaire pas");
            Assert.That(lumiere.range, Is.EqualTo(marchand.decor.porteeDUnFeu), "le feu n'a pas la portée d'un feu du décor");
            Assert.That(lumiere.intensity, Is.EqualTo(reglagesDeLaRun.intensiteDuFeuDeLaVeilleuse), "le feu n'a pas l'intensité que lui donnent les réglages de la run");
            Assert.That(lumiere.intensity, Is.LessThan(marchand.decor.intensiteDUnFeu), "le feu de la veilleuse éclaire autant qu'un feu du décor");
            Assert.That(lumiere.shadows, Is.EqualTo(LightShadows.None));
            var corps = marchand.Veilleuse.Corps.GetComponentsInChildren<SkinnedMeshRenderer>();
            Assert.That(corps.Any(r => r.enabled && r.bones.Length > 0), Is.True, "la veilleuse n'a pas de corps pesé sur un squelette");
            Assert.That(marchand.Veilleuse.Corps.GetComponent<Animator>().isHuman, Is.True, "le corps de la veilleuse n'est pas humanoïde");
        }

        // La porte de la halte passée, puis à la halte suivante la relance : rien de la veilleuse ni de son feu ne reste
        // allumé, ni rendu, ni lumière.
        [Test]
        public void LaPortePasseeEtLaRelanceNeLaissentRien()
        {
            AllerALaHalte();
            Assert.That(marchand.FeuVisible && marchand.VeilleuseVisible, Is.True, "la halte ne pose pas la veilleuse et son feu : le test ne prouve rien");
            Franchir(0);
            RienNEstAllume("la porte de la halte passée");

            relance.Relancer();
            Image(atteint + PAS);
            RienNEstAllume("la relance");
            Assert.That(marchand.Veilleuse, Is.Not.Null, "la veilleuse a été détruite au lieu d'être cachée");
        }

        // Après une halte retirée, la relance en pleine halte ne laisse rien non plus.
        [Test]
        public void LaRelanceAMiHalteNeLaissePasLaVeilleuse()
        {
            AllerALaHalte();
            Assert.That(marchand.VeilleuseVisible, Is.True, "la halte ne pose pas la veilleuse : le test ne prouve rien");
            relance.Relancer();
            Image(atteint + PAS);
            RienNEstAllume("la relance à la halte");
        }

        void RienNEstAllume(string quand)
        {
            Assert.That(marchand.FeuVisible, Is.False, quand + ", le feu reste");
            Assert.That(marchand.VeilleuseVisible, Is.False, quand + ", la veilleuse reste");
            var feu = marchand.Feu != null ? marchand.Feu.transform : null;
            var veilleuse = marchand.Veilleuse != null ? marchand.Veilleuse.transform : null;
            var allumes = marchand.GetComponentsInChildren<Renderer>().Where(r => (feu != null && r.transform.IsChildOf(feu)) || (veilleuse != null && r.transform.IsChildOf(veilleuse))).Select(r => r.name).ToList();
            Assert.That(allumes, Is.Empty, quand + ", un rendu de la veilleuse ou de son feu reste allumé");
            Assert.That(marchand.GetComponentsInChildren<Light>(), Is.Empty, quand + ", la lumière du feu reste allumée");
        }

        // À sa place de départ, le héros est hors de portée : elle regarde son feu. À portée de chaque place de l'étal, elle
        // lui fait face en moins d'une seconde ; reparti à sa place de départ, elle revient vers le feu en moins d'une seconde.
        [Test]
        public void ElleFaitFaceAuHerosAPorteeDeChaquePlaceEtRevientVersSonFeu()
        {
            Assert.That(reglagesDeLaRun.vitesseDuRegard, Is.GreaterThan(0), "le regard n'a pas de vitesse : le test ne prouve rien");
            AllerALaHalte();
            var veilleuse = marchand.Veilleuse;
            Assert.That(veilleuse, Is.Not.Null, "la halte n'a pas de veilleuse : le test ne prouve rien");
            int images = ImagesEnMoinsDUneSeconde;
            Assert.That(images, Is.GreaterThan(0));

            var depart = run.PlaceDeDepart;
            var ecart = depart - veilleuse.transform.position;
            ecart.y = 0;
            Assert.That(ecart.magnitude, Is.GreaterThanOrEqualTo(reglagesDeLaRun.distanceDuRegard), "le héros à sa place de départ est à portée de la veilleuse");
            Avancer(images);
            Assert.That(veilleuse.RegardeLeHeros, Is.False);
            Assert.That(EcartDuRegard(veilleuse.Feu), Is.LessThan(TOLERANCE_DU_REGARD), "le héros hors de portée, elle ne regarde pas son feu");

            foreach (string emplacement in marchand.Emplacements)
            {
                var ou = DevantLaPlace(emplacement);
                controle.Placer(ou + Vector3.up);
                Physics.SyncTransforms();
                Assert.That(marchand.EmplacementAPortee(), Is.EqualTo(emplacement), "le héros n'a pas la place de « " + emplacement + " » à portée : le test ne prouve rien");
                Avancer(images);
                Assert.That(veilleuse.RegardeLeHeros, Is.True, "le héros devant « " + emplacement + " » n'est pas à portée de la veilleuse");
                Assert.That(EcartDuRegard(controle.transform.position), Is.LessThan(TOLERANCE_DU_REGARD), "devant « " + emplacement + " », elle ne fait pas face au héros en moins d'une seconde");

                controle.Placer(depart + Vector3.up);
                Physics.SyncTransforms();
                Avancer(images);
                Assert.That(veilleuse.RegardeLeHeros, Is.False);
                Assert.That(EcartDuRegard(veilleuse.Feu), Is.LessThan(TOLERANCE_DU_REGARD), "reparti de « " + emplacement + " », elle ne revient pas vers son feu en moins d'une seconde");
            }
        }

        // Le regard tourne à sa vitesse, pas plus : en une image, le héros passé derrière elle, elle n'a tourné que de la
        // vitesse fois la durée de l'image.
        [Test]
        public void LeRegardTourneASaVitesseSurLHorlogeAudio()
        {
            AllerALaHalte();
            var veilleuse = marchand.Veilleuse;
            float avant = veilleuse.Regard;
            var derriere = veilleuse.transform.position - (veilleuse.Feu - veilleuse.transform.position).normalized;
            controle.Placer(derriere + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            float attendu = reglagesDeLaRun.vitesseDuRegard * (float)(PAS * DureeDUnTemps);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(avant, veilleuse.Regard)), Is.EqualTo(attendu).Within(TOLERANCE_DU_REGARD), "le regard ne tourne pas de sa vitesse fois la durée de l'image");
            Assert.That(VeilleuseDeLaHalte.Tourner(0, 90, 60, 0.5), Is.EqualTo(30).Within(1e-4));
            Assert.That(VeilleuseDeLaHalte.Tourner(0, 90, 60, 5), Is.EqualTo(90).Within(1e-4));
            Assert.That(Mathf.DeltaAngle(VeilleuseDeLaHalte.Tourner(170, -170, 60, 0.1), 176), Is.EqualTo(0).Within(1e-3), "le regard ne tourne pas par le plus court");
        }

        // Combat suspendu, le héros passé à portée : elle ne tourne pas et son repos n'avance pas ; repris, elle tourne.
        [Test]
        public void CombatSuspenduElleNeTournePas()
        {
            AllerALaHalte();
            var veilleuse = marchand.Veilleuse;
            Avancer(ImagesEnMoinsDUneSeconde);
            float regard = veilleuse.Regard;
            double temps = veilleuse.Temps;
            Assert.That(temps, Is.GreaterThan(0), "son repos n'avance pas : le test ne prouve rien");

            controle.Placer(DevantLaPlace(marchand.Emplacements[0]) + Vector3.up);
            Physics.SyncTransforms();
            controle.SuspendreLeCombat(true);
            Avancer(ImagesEnMoinsDUneSeconde);
            Assert.That(veilleuse.Regard, Is.EqualTo(regard), "elle tourne pendant que le combat est suspendu");
            Assert.That(veilleuse.Temps, Is.EqualTo(temps), "son repos avance pendant que le combat est suspendu");

            controle.SuspendreLeCombat(false);
            Avancer(ImagesEnMoinsDUneSeconde);
            Assert.That(EcartDuRegard(controle.transform.position), Is.LessThan(TOLERANCE_DU_REGARD), "le combat repris, elle ne se tourne pas vers le héros");
        }

        // Les feux du décor de la halte, au plus le plafond de la donnée, plus celui de l'étal, tiennent dans les lumières
        // qu'un objet reçoit : chacun éclaire le sol.
        [Test]
        public void LesFeuxDeLaHalteEtCeluiDeLEtalTiennentDansLesLumieresParObjet()
        {
            var decor = DecorDesSallesTests.DecorLivre();
            var halte = decor.DecorDe(DecorDesSalles.HALTE);
            Assert.That(halte, Is.Not.Null, "la halte n'a pas de décor");
            int feux = Math.Min(halte.places.Count(p => p != null && p.cle == FormesDuDecor.CLE_FEU), decor.feuxParSalleAuPlus);
            Assert.That(feux, Is.GreaterThan(0), "la halte n'a aucun feu de décor : le test ne prouve rien");
            int lumieres = DecorDesSallesTests.LumieresParObjet();
            Assert.That(feux + 1, Is.LessThanOrEqualTo(lumieres), "les " + feux + " feux de la halte et celui de l'étal dépassent les " + lumieres + " lumières qu'un objet reçoit");
        }

        // Ce que la place au sol `centre`, de rayon `rayon`, coupe : le plateau de l'étal (son rectangle à plat) et chaque place
        // du décor de la halte (sa boîte, à son rayon circonscrit).
        List<string> FautesAuSol(string quoi, Vector3 centre, float rayon)
        {
            var fautes = new List<string>();
            var plateau = marchand.Plateau.transform;
            var local = Quaternion.Inverse(plateau.rotation) * (centre - plateau.position);
            float dx = Mathf.Max(0, Mathf.Abs(local.x) - plateau.lossyScale.x / 2);
            float dz = Mathf.Max(0, Mathf.Abs(local.z) - plateau.lossyScale.z / 2);
            if (Mathf.Sqrt(dx * dx + dz * dz) <= rayon) fautes.Add(quoi + " coupe le plateau de l'étal");
            var decor = marchand.decor;
            foreach (var place in decor.DecorDe(DecorDesSalles.HALTE).places)
            {
                var gabarit = decor.GabaritDe(place.cle);
                var ou = salle.transform.position + new Vector3(place.x, 0, place.z);
                var ecart = ou - centre;
                ecart.y = 0;
                float rayonDeLaPlace = gabarit.cote * place.taille / 2 * Mathf.Sqrt(2);
                if (ecart.magnitude <= rayon + rayonDeLaPlace) fautes.Add(quoi + " coupe « " + place.cle + " » en (" + place.x + ", " + place.z + ")");
            }
            return fautes;
        }

        // Rouge d'abord : au sol, le feu et la veilleuse ne coupent ni le plateau ni les places du décor de la halte ; une
        // veilleuse posée sur le plateau, ou sur une place du décor, est vue.
        [Test]
        public void AuSolLeFeuEtLaVeilleuseNeCoupentNiLePlateauNiLeDecorDeLaHalte()
        {
            AllerALaHalte();
            var gabaritDuFeu = marchand.decor.GabaritDe(FormesDuDecor.CLE_FEU);
            float rayonDuFeu = gabaritDuFeu.cote / 2 * Mathf.Sqrt(2);
            Assert.That(HabilleurStudio.Bornes(marchand.Veilleuse.Corps, out var bornes), Is.True, "la veilleuse n'a aucun rendu allumé : le test ne prouve rien");
            float rayonDeLaVeilleuse = Mathf.Max(bornes.extents.x, bornes.extents.z);
            Assert.That(rayonDeLaVeilleuse, Is.GreaterThan(0));

            var fautes = FautesAuSol("le feu", marchand.Feu.transform.position, rayonDuFeu)
                .Concat(FautesAuSol("la veilleuse", marchand.Veilleuse.transform.position, rayonDeLaVeilleuse)).ToList();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            Assert.That(FautesAuSol("une veilleuse forgée", marchand.Plateau.transform.position, rayonDeLaVeilleuse), Has.Some.Contains("plateau"), "une veilleuse sur le plateau n'est pas vue");
            var place = marchand.decor.DecorDe(DecorDesSalles.HALTE).places[0];
            var surLeDecor = salle.transform.position + new Vector3(place.x, 0, place.z);
            Assert.That(FautesAuSol("une veilleuse forgée", surLeDecor, rayonDeLaVeilleuse), Has.Some.Contains(place.cle), "une veilleuse sur le décor de la halte n'est pas vue");
        }

        // Rouge d'abord : une halte sans corps de veilleuse le dit en erreur au journal, une fois, et n'a pas de veilleuse ;
        // l'étal reste posé et jouable, et le feu brûle.
        [Test]
        public void UneHalteSansVeilleuseEstVueFautiveEtLEtalResteJouable()
        {
            marchand.veilleuse = null;
            LogAssert.Expect(LogType.Error, new Regex("^" + Regex.Escape(MarchandDeLaHalte.PHRASE_SANS_VEILLEUSE)));
            AllerALaHalte();
            Assert.That(marchand.Veilleuse, Is.Null, "une halte sans corps de veilleuse en a une");
            Assert.That(marchand.VeilleuseVisible, Is.False);
            Assert.That(marchand.FeuVisible, Is.True, "sans veilleuse, le feu ne brûle plus");
            string emplacement = marchand.Emplacements[0];
            AllerA(emplacement);
            Avancer(1);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
