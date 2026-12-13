using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le marchand de la halte : l'étal que le cœur dresse (`Run.Etal`), montré en scène, et le bouton qui y achète.
    //   - À l'image où la run entre dans une halte, il pose une place par objet de l'étal, dans l'ordre des emplacements,
    //     de gauche à droite : en rang, `distanceDeLEtal` devant la place de départ du héros, du côté des portes, à
    //     `ecartEntreLesObjetsDeLEtal` l'une de l'autre, sur un plateau froid posé au sol. Chaque objet est une forme simple
    //     de `tailleDeLObjet`, son centre à `hauteurDeLObjet` du sol, teinte de la couleur de sa rareté, comme au seuil. Il
    //     les retire quand la run quitte la halte (la porte, la relance).
    //   - Une place montre l'objet à vendre ; achetée, l'ancien objet que le héros y a laissé, et rien s'il ne portait rien :
    //     la place reste, pour que le même bouton reprenne l'achat.
    //   - La place la plus proche du héros, à plat, à `rayonDuButin` au plus, est à portée. Le bouton d'équipement pressé à
    //     cette image y achète l'objet à vendre, ou reprend l'achat qui y a été fait, par la run (`EchangerALEtal`) : le cœur
    //     décide, au prix de la rareté lu dans le fichier de run. Hors de portée, entrées coupées, combat suspendu ou héros
    //     tombé, le bouton ne fait rien. Sans assez de cuivre, il ne fait rien et ne coûte rien : ni note, ni bourse, ni
    //     équipement, ni étal. Il n'est ni un geste, ni jugé sur le temps : il ne nourrit ni le combo ni l'ultime.
    //   - Un achat ou une reprise fait sonner tout de suite la note de la rareté (`ButinDuSeuil.Sonner`) : celle de l'objet
    //     équipé, ou de celui revenu sur l'étal quand le héros reprend rien ; l'équipement le signale (`Annoncer`). Le
    //     morceau n'en change pas.
    //   - Avec l'étal, il pose la veilleuse et son feu (`VeilleuseDeLaHalte`) : le feu est la clé `decor:feu-funeraire` du
    //     décor des salles, dans la boîte de son gabarit, avec sa lumière (`PoseurDuDecor.Habiller`) à l'intensité
    //     `intensiteDuFeuDeLaVeilleuse` des réglages de la run, sa portée et sa couleur restant celles du décor ; la veilleuse, le corps
    //     de `CorpsDeLaVeilleuse`. Ni l'un ni l'autre n'a de collision ; il les retire avec l'étal. À chaque image, la
    //     veilleuse avance des secondes de l'horloge audio passées depuis l'image d'avant, aucune combat suspendu. Sans décor
    //     ou sans corps sans faute, il le dit une fois au journal, en erreur, et l'étal reste jouable sans eux.
    // Les distances et la couleur du plateau viennent de `reglages` ; le rayon, la forme et les couleurs des raretés, des
    // réglages du butin du seuil.
    public sealed class MarchandDeLaHalte : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        // La moitié : le milieu d'un rang, le milieu de deux portes, la mi-épaisseur du plateau.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ReglagesDeLaRun reglages;
        public ControleDeLaRun run;
        public ControleDuHeros heros;
        public EquipementDuHeros equipement;
        [Tooltip("le butin du seuil : ses réglages donnent le rayon, la forme et les couleurs des raretés, et il fait sonner la note")]
        public ButinDuSeuil seuil;
        [Tooltip("la salle : ses portes disent de quel côté se pose l'étal, son départ la hauteur du sol")]
        public ControleDeLaSalle salle;
        [Tooltip("la matière des objets et du plateau, teinte par place : froide, jamais celle du danger")]
        public Material matiere;
        [Tooltip("le décor des salles : le gabarit et la lumière du feu de la veilleuse")]
        public DecorDesSalles decor;
        [Tooltip("les modèles du Studio ; sans lui, le feu garde sa forme simple")]
        public CatalogueDesAssetsStudio catalogue;
        [Tooltip("le corps de la veilleuse, rempli par l'éditeur depuis son dossier de Modeles/")]
        public CorpsDeLaVeilleuse veilleuse;

        public const string NOM_DU_FEU = "Feu de la veilleuse";
        public const string PHRASE_SANS_FEU = "MARCHAND : la halte n'a pas de feu : il manque le décor des salles ou le gabarit de " + FormesDuDecor.CLE_FEU + " sur ";
        public const string PHRASE_SANS_VEILLEUSE = "MARCHAND : la halte n'a pas de veilleuse : son corps manque ou a des fautes sur ";

        readonly List<string> emplacements = new List<string>();
        readonly List<Vector3> positions = new List<Vector3>();
        readonly List<GameObject> formes = new List<GameObject>();
        GameObject plateau;
        MaterialPropertyBlock teinte;
        // L'étal du cœur montré ; nul hors d'une halte.
        Etal etal;
        ControleDeLaRun runBranchee;
        Transform feu;
        VeilleuseDeLaHalte laVeilleuse;
        bool sansFeuDit, sansVeilleuseDit;
        // Les échantillons de l'horloge audio lus à l'image d'avant ; -1 sans lecture.
        long dernierEchantillon = -1;

        // Vrai tant que l'étal d'une halte est montré.
        public bool Pose => etal != null;
        // Les emplacements des places de l'étal, de gauche à droite ; aucun hors d'une halte.
        public IReadOnlyList<string> Emplacements => emplacements;
        // Le plateau sous les objets ; nul tant qu'aucun étal n'a été posé.
        public GameObject Plateau => plateau;
        public bool PlateauVisible => plateau != null && plateau.activeSelf;
        // Les achats et les reprises faits depuis le début.
        public int Echanges { get; private set; }
        // Les pressions à portée que le cœur a refusées (sans assez de cuivre) depuis le début.
        public int Refus { get; private set; }
        // Le feu de la veilleuse et sa lumière ; nuls tant qu'aucun n'a été posé, ou sans décor.
        public GameObject Feu => feu != null ? feu.gameObject : null;
        public bool FeuVisible => feu != null && feu.gameObject.activeSelf;
        public Light LumiereDuFeu { get; private set; }
        // La veilleuse ; nulle tant qu'aucune n'a été posée, ou sans corps sans faute.
        public VeilleuseDeLaHalte Veilleuse => laVeilleuse;
        public bool VeilleuseVisible => laVeilleuse != null && laVeilleuse.gameObject.activeSelf;

        bool Pret => reglages != null && run != null && heros != null && equipement != null && seuil != null && seuil.reglages != null && salle != null;
        ReglagesDuButin DuButin => seuil.reglages;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("MARCHAND : il manque les réglages de la run, la run, le héros, l'équipement, le seuil ou la salle sur " + name);
            enabled = false;
        }

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void OnDestroy()
        {
            Debrancher();
            foreach (var forme in formes)
                if (forme != null) Detruire(forme);
            formes.Clear();
            if (plateau != null) Detruire(plateau);
            if (feu != null) Detruire(feu.gameObject);
            if (laVeilleuse != null) Detruire(laVeilleuse.gameObject);
        }

        void Update() => Actualiser();

        // Suit les portes de la run, une seule fois même si on l'appelle deux fois : l'étal se pose ou se retire à l'image où
        // une porte est passée.
        public void Brancher()
        {
            Debrancher();
            if (run == null) return;
            runBranchee = run;
            runBranchee.UnePorteEstPassee += Suivre;
        }

        void Debrancher()
        {
            if (runBranchee == null) return;
            runBranchee.UnePorteEstPassee -= Suivre;
            runBranchee = null;
        }

        // Une image de l'étal : il suit la halte, la veilleuse avance, puis le bouton d'équipement pressé à cette image, à
        // portée, y achète ou y reprend un achat.
        public void Actualiser()
        {
            if (!Pret) return;
            Suivre();
            AvancerLaVeilleuse();
            if (!Pose || heros.EntreesCoupees || heros.CombatSuspendu || heros.Tombe) return;
            if (!heros.Entrees.Equiper.WasPressedThisFrame()) return;
            Echanger();
        }

        // Le seul geste de l'étal, pour le contrôle de la manette : acheter ou reprendre, par l'action que `Actualiser`
        // lit. Aucun sans héros.
        public GesteDuJoueur[] Gestes => heros != null
            ? new[] { new GesteDuJoueur("acheter ou reprendre à l'étal", heros.Entrees.Equiper) }
            : new GesteDuJoueur[0];

        // Pose l'étal de la halte où la run vient d'entrer, ou le retire quand elle n'est plus à la halte.
        void Suivre()
        {
            if (!Pret) return;
            var dresse = run.EnHalte ? run.Run.Etal : null;
            if (ReferenceEquals(dresse, etal)) return;
            Retirer();
            if (dresse != null) Poser(dresse);
        }

        // Pose une place par objet de `dresse`, dans l'ordre des emplacements, en rang devant la place de départ.
        void Poser(Etal dresse)
        {
            etal = dresse;
            foreach (string emplacement in dresse.Butin.Emplacements)
                if (dresse.AVendre(emplacement) != null) emplacements.Add(emplacement);
            if (emplacements.Count == 0) return;

            var depart = run.PlaceDeDepart;
            var portes = MilieuDesPortes(salle, depart);
            float sol = SolDe(salle);
            positions.AddRange(Places(reglages, depart, portes, sol, emplacements.Count));
            var milieu = depart + VersLesPortes(depart, portes) * reglages.distanceDeLEtal;
            milieu.y = sol;
            PoserLePlateau(milieu, VersLesPortes(depart, portes));
            Montrer();
            PoserLaVeilleuseEtSonFeu(depart, portes, sol);
        }

        // Pose le feu et la veilleuse à leurs places (`VeilleuseDeLaHalte.PlaceDuFeu`, `PlaceDeLaVeilleuse`), chacun fabriqué
        // une seule fois ; ce qui ne se fabrique pas est dit une fois au journal.
        void PoserLaVeilleuseEtSonFeu(Vector3 depart, Vector3 portes, float sol)
        {
            var placeDuFeu = VeilleuseDeLaHalte.PlaceDuFeu(reglages, depart, portes, sol);
            if (FabriquerLeFeu())
            {
                feu.SetPositionAndRotation(placeDuFeu, Quaternion.LookRotation(VersLesPortes(depart, portes), Vector3.up));
                feu.gameObject.SetActive(true);
            }
            if (FabriquerLaVeilleuse())
                laVeilleuse.Poser(VeilleuseDeLaHalte.PlaceDeLaVeilleuse(reglages, depart, portes, sol), placeDuFeu);
            dernierEchantillon = EchantillonsLus();
        }

        // Le feu, caché, fabriqué une seule fois : la clé du feu dans la boîte de son gabarit et sa lumière. Faux sans décor
        // ou sans gabarit du feu, dit une fois au journal.
        bool FabriquerLeFeu()
        {
            if (feu != null) return true;
            if (sansFeuDit) return false;
            var objet = new GameObject(NOM_DU_FEU).transform;
            objet.SetParent(transform, false);
            if (!PoseurDuDecor.Habiller(objet, FormesDuDecor.CLE_FEU, 1, decor, catalogue, out var lumiere))
            {
                Detruire(objet.gameObject);
                sansFeuDit = true;
                Debug.LogError(PHRASE_SANS_FEU + name);
                return false;
            }
            foreach (var collision in objet.GetComponentsInChildren<Collider>(true))
            {
                collision.enabled = false;
                Detruire(collision);
            }
            foreach (var rendu in objet.GetComponentsInChildren<Renderer>(true)) rendu.shadowCastingMode = ShadowCastingMode.Off;
            // Posé sur le sol jouable, il éclaire à son intensité à lui : la zone du danger y tranche encore.
            lumiere.intensity = reglages.intensiteDuFeuDeLaVeilleuse;
            objet.gameObject.SetActive(false);
            feu = objet;
            LumiereDuFeu = lumiere;
            return true;
        }

        // La veilleuse, cachée, fabriquée une seule fois du corps livré. Faux sans corps, ou s'il a des fautes, dit une fois
        // au journal.
        bool FabriquerLaVeilleuse()
        {
            if (laVeilleuse != null) return true;
            if (sansVeilleuseDit) return false;
            var fautes = veilleuse != null ? veilleuse.Fautes() : new List<string> { "aucun corps de la veilleuse" };
            if (fautes.Count == 0) laVeilleuse = VeilleuseDeLaHalte.Fabriquer(transform, veilleuse, reglages);
            if (laVeilleuse != null) return true;
            if (fautes.Count == 0) fautes.Add("son modèle n'a pas d'Animator");
            sansVeilleuseDit = true;
            Debug.LogError(PHRASE_SANS_VEILLEUSE + name + " : " + string.Join(" ; ", fautes));
            return false;
        }

        // Les échantillons joués de l'horloge audio, sur tous les morceaux ; -1 sans horloge partie.
        long EchantillonsLus() => run != null && run.horloge != null && run.horloge.Commence ? run.horloge.EchantillonsDeTousLesMorceaux : -1;

        // La veilleuse montrée avance des secondes de l'horloge audio passées depuis l'image d'avant, aucune combat suspendu.
        void AvancerLaVeilleuse()
        {
            long lus = EchantillonsLus();
            long ecoules = dernierEchantillon >= 0 && lus >= 0 ? Math.Max(0, lus - dernierEchantillon) : 0;
            dernierEchantillon = lus;
            if (!VeilleuseVisible) return;
            var lue = run.horloge != null ? run.horloge.Horloge : null;
            double secondes = heros.CombatSuspendu || lue == null || lue.Frequence <= 0 ? 0 : ecoules / (double)lue.Frequence;
            laVeilleuse.Avancer(secondes, heros.transform.position);
        }

        // Les points du sol des `nombre` places d'un étal, de gauche à droite : en rang, `distanceDeLEtal` devant `depart`,
        // vers `portes`, à `ecartEntreLesObjetsDeLEtal` l'une de l'autre, à la hauteur `sol`. Une fonction pure : la scène
        // et les tests de place la partagent.
        public static List<Vector3> Places(ReglagesDeLaRun reglages, Vector3 depart, Vector3 portes, float sol, int nombre)
        {
            var places = new List<Vector3>();
            var versLesPortes = VersLesPortes(depart, portes);
            var aDroite = Vector3.Cross(Vector3.up, versLesPortes);
            var milieu = depart + versLesPortes * reglages.distanceDeLEtal;
            milieu.y = sol;
            float premier = -(nombre - 1) * MOITIE;
            for (int i = 0; i < nombre; i++)
                places.Add(milieu + aDroite * ((premier + i) * reglages.ecartEntreLesObjetsDeLEtal));
            return places;
        }

        // La direction, à plat, de `depart` vers `portes` ; devant (z) quand ils sont l'un sur l'autre.
        public static Vector3 VersLesPortes(Vector3 depart, Vector3 portes)
        {
            var vers = portes - depart;
            vers.y = 0;
            return vers.sqrMagnitude > 0 ? vers.normalized : Vector3.forward;
        }

        // Le milieu des deux portes de `salle`, ou sa seule porte ; devant `depart` sans porte.
        public static Vector3 MilieuDesPortes(ControleDeLaSalle salle, Vector3 depart)
        {
            if (salle.porte == null) return depart + Vector3.forward;
            var porte = salle.porte.transform.position;
            return salle.secondePorte != null ? (porte + salle.secondePorte.transform.position) * MOITIE : porte;
        }

        // La hauteur du sol de `salle` : celle de son cercle de départ, ou la sienne.
        public static float SolDe(ControleDeLaSalle salle) => salle.depart != null ? salle.depart.position.y : salle.transform.position.y;

        // Retire l'étal : les formes, le plateau, le feu et la veilleuse se cachent.
        public void Retirer()
        {
            etal = null;
            emplacements.Clear();
            positions.Clear();
            foreach (var forme in formes)
                if (forme != null) forme.SetActive(false);
            if (plateau != null) plateau.SetActive(false);
            if (feu != null) feu.gameObject.SetActive(false);
            if (laVeilleuse != null) laVeilleuse.gameObject.SetActive(false);
        }

        // L'objet que la place de `emplacement` montre : celui à vendre, ou, acheté, celui que le héros y a laissé (nul s'il
        // ne portait rien) ; nul sans place à cet emplacement.
        public Objet ObjetDe(string emplacement)
        {
            if (!APlace(emplacement)) return null;
            return etal.Achete(emplacement) ? etal.Laisse(emplacement) : etal.AVendre(emplacement);
        }

        // Le cuivre du geste de la place de `emplacement` : le prix de l'objet à vendre, lu dans le fichier de run, ou,
        // acheté, le prix payé que la reprise rend ; -1 sans place à cet emplacement.
        public int PrixDe(string emplacement)
        {
            if (!APlace(emplacement)) return -1;
            return etal.Achete(emplacement) ? etal.PrixPaye(emplacement) : etal.Prix(emplacement);
        }

        // Vrai si la place de `emplacement` montre un objet que le joueur n'avait jamais vu avant cette halte.
        public bool EstNouveau(string emplacement) => APlace(emplacement) && run.EstNouveau(ObjetDe(emplacement));

        // Vrai si l'objet de la place de `emplacement` a été acheté et peut être repris.
        public bool Achete(string emplacement) => APlace(emplacement) && etal.Achete(emplacement);

        // Le point du sol de la place de `emplacement` ; le zéro sans place.
        public Vector3 PositionDe(string emplacement)
        {
            int i = emplacements.IndexOf(emplacement);
            return i < 0 ? Vector3.zero : positions[i];
        }

        // La forme de la place de `emplacement` ; nulle sans place, ou tant qu'elle n'a rien montré.
        public GameObject FormeDe(string emplacement)
        {
            int i = emplacements.IndexOf(emplacement);
            return i < 0 || i >= formes.Count ? null : formes[i];
        }

        public bool FormeVisible(string emplacement)
        {
            var forme = FormeDe(emplacement);
            return forme != null && forme.activeSelf;
        }

        bool APlace(string emplacement) => etal != null && emplacements.Contains(emplacement);

        // L'emplacement de la place la plus proche du héros, à plat, à `rayonDuButin` au plus ; nul sans place à portée.
        public string EmplacementAPortee()
        {
            if (!Pose || heros == null) return null;
            string plusProche = null;
            float meilleure = float.MaxValue;
            for (int i = 0; i < emplacements.Count; i++)
            {
                var ecart = heros.transform.position - positions[i];
                ecart.y = 0;
                float distance = ecart.magnitude;
                if (distance > DuButin.rayonDuButin || distance >= meilleure) continue;
                meilleure = distance;
                plusProche = emplacements[i];
            }
            return plusProche;
        }

        // Achète l'objet de la place à portée, ou reprend l'achat qui y a été fait. Vrai si l'équipement et la bourse ont
        // changé ; faux sans place à portée ou si le cœur refuse (sans assez de cuivre) : rien ne change alors.
        public bool Echanger()
        {
            if (!Pret || !Pose) return false;
            string emplacement = EmplacementAPortee();
            if (emplacement == null) return false;
            bool reprise = etal.Achete(emplacement);
            var montre = ObjetDe(emplacement);
            if (!run.EchangerALEtal(emplacement))
            {
                Refus++;
                return false;
            }
            Echanges++;
            var porte = equipement.Porte(emplacement);
            var sonne = porte ?? (reprise ? ObjetDe(emplacement) : montre);
            if (sonne != null) seuil.Sonner(sonne.Rarete);
            equipement.Annoncer();
            Montrer();
            return true;
        }

        // Montre chaque place : la forme de l'objet qu'elle tient, teinte de sa rareté, ou rien.
        void Montrer()
        {
            for (int i = 0; i < emplacements.Count; i++)
            {
                var objet = ObjetDe(emplacements[i]);
                var forme = Forme(i);
                if (objet == null)
                {
                    forme.SetActive(false);
                    continue;
                }
                forme.transform.position = positions[i] + Vector3.up * DuButin.hauteurDeLObjet;
                forme.SetActive(true);
                Teindre(forme, seuil.CouleurDe(objet.Rarete));
            }
        }

        // Le plateau sous le rang : au sol, aussi large que le rang plus son débord de chaque côté, tourné vers les portes.
        void PoserLePlateau(Vector3 milieu, Vector3 versLesPortes)
        {
            if (plateau == null) plateau = Fabriquer("Plateau de l'étal");
            float largeur = (emplacements.Count - 1) * reglages.ecartEntreLesObjetsDeLEtal + DuButin.tailleDeLObjet + reglages.debordDuPlateau + reglages.debordDuPlateau;
            float profondeur = DuButin.tailleDeLObjet + reglages.debordDuPlateau + reglages.debordDuPlateau;
            plateau.transform.localScale = new Vector3(largeur, reglages.epaisseurDuPlateau, profondeur);
            plateau.transform.rotation = Quaternion.LookRotation(versLesPortes, Vector3.up);
            plateau.transform.position = milieu + Vector3.up * (reglages.epaisseurDuPlateau * MOITIE);
            plateau.SetActive(true);
            Teindre(plateau, reglages.couleurDuPlateau);
        }

        // La forme de la place `i`, fabriquée une seule fois : un cube de `tailleDeLObjet` de côté.
        GameObject Forme(int i)
        {
            while (formes.Count <= i)
            {
                var forme = Fabriquer("Objet de l'étal " + (formes.Count + 1));
                forme.transform.localScale = Vector3.one * DuButin.tailleDeLObjet;
                formes.Add(forme);
            }
            return formes[i];
        }

        // Un cube sans collision ni ombre portée, de la matière du marchand.
        GameObject Fabriquer(string nom)
        {
            var objet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            objet.name = nom;
            var collision = objet.GetComponent<Collider>();
            if (collision != null)
            {
                collision.enabled = false;
                Detruire(collision);
            }
            objet.transform.SetParent(transform, true);
            var rendu = objet.GetComponent<MeshRenderer>();
            if (matiere != null) rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            return objet;
        }

        void Teindre(GameObject objet, Color couleur)
        {
            if (teinte == null) teinte = new MaterialPropertyBlock();
            teinte.SetColor(COULEUR, couleur);
            objet.GetComponent<MeshRenderer>().SetPropertyBlock(teinte);
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
