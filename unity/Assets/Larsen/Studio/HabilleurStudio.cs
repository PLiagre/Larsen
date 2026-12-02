using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Relie automatiquement au lancement du jeu les assets enregistrés dans `CatalogueDesAssetsStudio`
    // (modèle 3D du héros, modèles d'ennemis par type, le boss sous son nom au catalogue, banques de sons de combat,
    // modèles des objets du butin).
    //   - Si le catalogue est absent ou vide, rien n'est créé en scène et le jeu garde ses formes simples.
    //   - Les modèles 3D posés en enfant (`ModeleStudio`) n'ont aucun collider : toute collision et portée
    //     restent portées par le `CharacterController` d'origine.
    //   - Les rendus du héros et des ennemis gardent leur éclair blanc au coup reçu (`GetComponentsInChildren<Renderer>`).
    //   - Sur les ennemis, les formes simples d'origine (`Silhouette …`) sont désactivées afin que `Montrer(true)`
    //     ne les rallume jamais par-dessus le modèle importé.
    //   - Le butin : à chaque image, chaque forme du seuil (`ButinDuSeuil`) et de l'étal (`MarchandDeLaHalte`) qui montre
    //     un objet est suivie. Quand l'objet montré change (posé, échangé, acheté, repris, ou la forme réemployée par une
    //     autre place), la forme prend le modèle rangé sous `objet:<nom>`, ou à défaut `arme:<nom>` (`HabillerObjet`), ou
    //     redevient la forme simple s'il n'en a pas. La forme garde sa place, sa teinte et sa visibilité : la cacher cache
    //     tout ce qu'elle porte. Les tailles viennent des réglages du butin et de ceux du décor (`ReglagesDuDecor`).
    public sealed class HabilleurStudio : MonoBehaviour
    {
        public const string NOM_MODELE = "ModeleStudio";
        public const string NOM_SOCLE = "Socle de l'objet";
        public const string PREFIXE_OBJET = "objet:";
        public const string PREFIXE_ARME = "arme:";
        const string PREFIXE_SILHOUETTE = "Silhouette";
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public CatalogueDesAssetsStudio catalogue;
        [Tooltip("les tailles du socle et des piliers")]
        public ReglagesDuDecor decor;

        readonly HashSet<int> habilles = new HashSet<int>();
        readonly Dictionary<string, int> indexVariations = new Dictionary<string, int>();
        // L'objet que chaque forme du butin montrait quand elle a été habillée (ou rendue à sa forme simple).
        readonly Dictionary<GameObject, Objet> objetsMontres = new Dictionary<GameObject, Objet>();
        ButinDuSeuil[] seuils;
        MarchandDeLaHalte[] marchands;
        bool butinCherche;
        ControleDuHeros herosSuivi;
        int coupsPortesConnus;
        AudioSource sourceAudio;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialiser()
        {
            var charge = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            if (charge == null || charge.EstVide) return;

            var hote = new GameObject("HabilleurStudio");
            DontDestroyOnLoad(hote);
            var habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = charge;
            habilleur.decor = Resources.Load<ReglagesDuDecor>(ReglagesDuDecor.NOM_RESSOURCE);
            if (habilleur.decor == null) Debug.LogError("STUDIO : les réglages du décor manquent dans Resources (" + ReglagesDuDecor.NOM_RESSOURCE + ")");
            habilleur.AppliquerDansLaScene();
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += SurSceneChargee;
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= SurSceneChargee;
            DetacherHeros();
        }

        void SurSceneChargee(Scene scene, LoadSceneMode mode)
        {
            habilles.Clear();
            objetsMontres.Clear();
            butinCherche = false;
            DetacherHeros();
            AppliquerDansLaScene();
        }

        void LateUpdate()
        {
            if (catalogue == null) return;
            if (herosSuivi == null)
            {
                AppliquerAuHeros();
            }
            else if (herosSuivi.CoupsPortes != coupsPortesConnus)
            {
                if (herosSuivi.CoupsPortes > coupsPortesConnus)
                    JouerSon("impact");
                coupsPortesConnus = herosSuivi.CoupsPortes;
            }
            AppliquerAuxEnnemis();
            AppliquerAuButin();
        }

        public void AppliquerDansLaScene()
        {
            if (catalogue == null) return;
            AppliquerAuHeros();
            AppliquerAuxEnnemis();
            AppliquerAuButin();
        }

        // Suit l'objet que montre chaque forme du seuil et de l'étal : une forme dont l'objet a changé depuis la dernière
        // fois est habillée de son modèle, ou rendue à sa forme simple. Une forme cachée ne change pas.
        public void AppliquerAuButin()
        {
            if (catalogue == null || catalogue.objets == null || catalogue.objets.Count == 0) return;
            ChercherLeButin();
            foreach (var seuil in seuils)
            {
                if (seuil == null)
                {
                    butinCherche = false;
                    continue;
                }
                if (seuil.reglages == null) continue;
                Suivre(seuil.Forme, seuil.FormeVisible ? seuil.AuSol : null, seuil);
            }
            foreach (var marchand in marchands)
            {
                if (marchand == null)
                {
                    butinCherche = false;
                    continue;
                }
                var teintes = marchand.seuil;
                if (teintes == null || teintes.reglages == null) continue;
                var emplacements = marchand.Emplacements;
                for (int i = 0; i < emplacements.Count; i++)
                {
                    string emplacement = emplacements[i];
                    Suivre(marchand.FormeDe(emplacement), marchand.FormeVisible(emplacement) ? marchand.ObjetDe(emplacement) : null, teintes);
                }
            }
        }

        // Retrouve une fois par scène le seuil et l'étal ; un composant détruit fait chercher de nouveau.
        void ChercherLeButin()
        {
            if (butinCherche && seuils != null && marchands != null) return;
            seuils = Object.FindObjectsByType<ButinDuSeuil>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            marchands = Object.FindObjectsByType<MarchandDeLaHalte>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            butinCherche = true;
        }

        // `forme` montre `objet` : si ce n'est plus celui qu'elle montrait, elle prend son modèle, ou sa forme simple.
        void Suivre(GameObject forme, Objet objet, ButinDuSeuil teintes)
        {
            if (forme == null || objet == null) return;
            if (objetsMontres.TryGetValue(forme, out var montre) && ReferenceEquals(montre, objet)) return;
            objetsMontres[forme] = objet;
            var modele = ModeleDeLObjet(catalogue, objet);
            if (modele == null || HabillerObjet(forme, modele, teintes.CouleurDe(objet.Rarete), teintes.reglages, decor) == null)
                DeshabillerObjet(forme);
        }

        // Le modèle d'un objet du butin : celui rangé sous `objet:<nom>`, ou à défaut sous `arme:<nom>` ; nul sans l'un ni
        // l'autre.
        public static GameObject ModeleDeLObjet(CatalogueDesAssetsStudio catalogue, Objet objet)
        {
            if (catalogue == null || objet == null) return null;
            var modele = catalogue.ModeleObjet(PREFIXE_OBJET + objet.Nom);
            return modele != null ? modele : catalogue.ModeleObjet(PREFIXE_ARME + objet.Nom);
        }

        // Habille la forme simple d'un objet du butin (un cube centré à `hauteurDeLObjet`) de son modèle : le rendu du cube
        // s'éteint, sa teinte reste. Le modèle, sous la forme (`ModeleStudio`), garde ses proportions et est ramené pour que
        // sa plus grande dimension, d'après les bornes de ses rendus, vaille `tailleDeLObjet` ; le centre de ses bornes est
        // au centre de la forme. Sous lui, le socle (`Socle de l'objet`) : un pavé plat de `coteDuSocle` de côté et
        // `epaisseurDuSocle` d'épaisseur, son dessus au bas du modèle, de la matière de la forme teinte de `couleur`, sans
        // ombre portée. Ni le modèle ni le socle n'ont de collision. Rend le modèle posé ; nul, sans rien changer, si un
        // argument manque ou si le modèle n'a aucun rendu.
        public static GameObject HabillerObjet(GameObject forme, GameObject modele, Color couleur, ReglagesDuButin butin, ReglagesDuDecor decor)
        {
            if (forme == null || modele == null || butin == null || decor == null) return null;
            var instance = Instantiate(modele);
            RetirerLesCollisions(instance);
            instance.transform.position = Vector3.zero;
            if (!Bornes(instance, out var bornes) || !(PlusGrandCote(bornes.size) > 0))
            {
                Detruire(instance);
                return null;
            }
            RetirerEnfant(forme.transform, NOM_MODELE);
            RetirerEnfant(forme.transform, NOM_SOCLE);

            // Sans parent, l'échelle propre est celle du monde ; la racine à l'origine, les bornes grandissent autour d'elle.
            float facteur = butin.tailleDeLObjet / PlusGrandCote(bornes.size);
            var centre = forme.transform.position;
            instance.name = NOM_MODELE;
            instance.transform.localScale *= facteur;
            instance.transform.position = centre - bornes.center * facteur;
            instance.transform.SetParent(forme.transform, true);

            var socle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            socle.name = NOM_SOCLE;
            RetirerLesCollisions(socle);
            float basDuModele = centre.y - bornes.extents.y * facteur;
            socle.transform.localScale = new Vector3(decor.coteDuSocle, decor.epaisseurDuSocle, decor.coteDuSocle);
            socle.transform.position = new Vector3(centre.x, basDuModele - decor.epaisseurDuSocle * MOITIE, centre.z);
            socle.transform.SetParent(forme.transform, true);

            var renduDuSocle = socle.GetComponent<MeshRenderer>();
            renduDuSocle.shadowCastingMode = ShadowCastingMode.Off;
            var renduDeLaForme = forme.GetComponent<MeshRenderer>();
            if (renduDeLaForme != null)
            {
                if (renduDeLaForme.sharedMaterial != null) renduDuSocle.sharedMaterial = renduDeLaForme.sharedMaterial;
                renduDeLaForme.enabled = false;
            }
            var teinte = new MaterialPropertyBlock();
            teinte.SetColor(COULEUR, couleur);
            renduDuSocle.SetPropertyBlock(teinte);
            return instance;
        }

        // Rend à une forme du butin sa forme simple : le modèle et le socle s'en vont, le rendu du cube revient.
        public static void DeshabillerObjet(GameObject forme)
        {
            if (forme == null) return;
            RetirerEnfant(forme.transform, NOM_MODELE);
            RetirerEnfant(forme.transform, NOM_SOCLE);
            var rendu = forme.GetComponent<MeshRenderer>();
            if (rendu != null) rendu.enabled = true;
        }

        // L'union des bornes des rendus actifs de `racine` ; faux s'il n'en a aucun.
        public static bool Bornes(GameObject racine, out Bounds bornes)
        {
            bornes = default;
            bool trouve = false;
            foreach (var rendu in racine.GetComponentsInChildren<Renderer>())
            {
                if (!rendu.enabled) continue;
                if (!trouve) bornes = rendu.bounds;
                else bornes.Encapsulate(rendu.bounds);
                trouve = true;
            }
            return trouve;
        }

        static float PlusGrandCote(Vector3 taille) => Mathf.Max(taille.x, Mathf.Max(taille.y, taille.z));

        // Retire l'enfant `nom` de `parent`. En jeu, la destruction attend la fin de l'image : l'enfant est d'abord caché et
        // renommé, pour qu'on ne le retrouve plus sous son nom.
        static void RetirerEnfant(Transform parent, string nom)
        {
            var enfant = parent.Find(nom);
            if (enfant == null) return;
            if (Application.isPlaying)
            {
                enfant.name = nom + " (retiré)";
                enfant.gameObject.SetActive(false);
            }
            Detruire(enfant.gameObject);
        }

        // Retire toute collision de `racine` et de ses enfants ; en jeu, elle est éteinte tout de suite.
        static void RetirerLesCollisions(GameObject racine)
        {
            foreach (var collision in racine.GetComponentsInChildren<Collider>(true))
            {
                collision.enabled = false;
                Detruire(collision);
            }
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }

        void AppliquerAuHeros()
        {
            var heros = Object.FindFirstObjectByType<ControleDuHeros>();
            if (heros == null) return;

            if (catalogue.modeleHeros != null && habilles.Add(heros.GetInstanceID()))
                HabillerHeros(heros, catalogue.modeleHeros);

            if (herosSuivi != heros)
            {
                DetacherHeros();
                herosSuivi = heros;
                coupsPortesConnus = heros.CoupsPortes;
                herosSuivi.UnGesteEstJuge += SurGesteDuHeros;
                herosSuivi.UnCoupEstRecu += SurCoupRecu;
            }
        }

        void DetacherHeros()
        {
            if (herosSuivi == null) return;
            herosSuivi.UnGesteEstJuge -= SurGesteDuHeros;
            herosSuivi.UnCoupEstRecu -= SurCoupRecu;
            herosSuivi = null;
            coupsPortesConnus = 0;
        }

        void AppliquerAuxEnnemis()
        {
            if (catalogue.modelesEnnemis == null || catalogue.modelesEnnemis.Count == 0) return;
            var cibles = Cible.Toutes;
            for (int i = 0; i < cibles.Count; i++)
            {
                if (cibles[i] is CorpsDuBoss boss && boss != null && boss.reglages != null)
                {
                    int idDuBoss = boss.GetInstanceID();
                    if (habilles.Contains(idDuBoss)) continue;
                    var modeleDuBoss = catalogue.ModeleEnnemi(boss.reglages.type);
                    if (modeleDuBoss == null) continue;
                    habilles.Add(idDuBoss);
                    HabillerBoss(boss, modeleDuBoss);
                    continue;
                }
                if (!(cibles[i] is ControleDeLEnnemi ennemi) || ennemi == null || ennemi.reglages == null) continue;
                int id = ennemi.GetInstanceID();
                if (habilles.Contains(id)) continue;
                var modele = catalogue.ModeleEnnemi(ennemi.reglages.type);
                if (modele == null) continue;
                habilles.Add(id);
                HabillerEnnemi(ennemi, modele);
            }
        }

        void SurGesteDuHeros(GesteDuHeros geste)
        {
            if (geste.Action == ActionDuHeros.Dash) JouerSon("dash");
            else if (geste.Action == ActionDuHeros.Parade) JouerSon("parade");
            else if (geste.Action == ActionDuHeros.Ultime) JouerSon("ultime");
            if (geste.SurLeTemps) JouerSon("geste_juste");
        }

        void SurCoupRecu(int degats)
        {
            if (degats > 0) JouerSon("coup_recu");
        }

        void JouerSon(string cle)
        {
            if (catalogue == null) return;
            var clips = catalogue.ClipsSon(cle);
            if (clips == null || clips.Length == 0) return;
            indexVariations.TryGetValue(cle, out int curseur);
            var clip = ChoisirClip(clips, ref curseur);
            indexVariations[cle] = curseur;
            if (clip == null) return;
            if (sourceAudio == null)
            {
                sourceAudio = gameObject.AddComponent<AudioSource>();
                sourceAudio.playOnAwake = false;
                sourceAudio.spatialBlend = 0;
            }
            sourceAudio.PlayOneShot(clip);
        }

        // Remplace le rendu de la capsule d'attente du héros par le modèle importé, pieds au bas du CharacterController
        // et sans collider, en préservant l'éclat d'impact et l'éclair blanc au coup reçu.
        public static GameObject HabillerHeros(ControleDuHeros heros, GameObject modele)
        {
            if (heros == null || modele == null) return null;
            var renduCapsule = heros.GetComponent<MeshRenderer>();
            if (renduCapsule != null && renduCapsule != heros.eclat)
                renduCapsule.enabled = false;

            float hauteur = heros.Corps != null ? heros.Corps.height : 0;
            return PoserModele(heros.transform, modele, -hauteur * MOITIE);
        }

        // Remplace la silhouette primitive d'un ennemi par le modèle importé, en désactivant les enfants `Silhouette …`
        // pour éviter qu'une remise en vue (`Montrer(true)`) ne les superpose au modèle.
        public static GameObject HabillerEnnemi(ControleDeLEnnemi ennemi, GameObject modele)
        {
            if (ennemi == null || modele == null) return null;
            var renduPropre = ennemi.GetComponent<MeshRenderer>();
            if (renduPropre != null) renduPropre.enabled = false;

            for (int i = 0; i < ennemi.transform.childCount; i++)
            {
                var enfant = ennemi.transform.GetChild(i);
                if (enfant.name.StartsWith(PREFIXE_SILHOUETTE))
                    enfant.gameObject.SetActive(false);
            }

            float hauteur = ennemi.CorpsDeLEnnemi != null ? ennemi.CorpsDeLEnnemi.height : 0;
            var instance = PoserModele(ennemi.transform, modele, -hauteur * MOITIE);
            if (instance != null && !ennemi.Touchable)
            {
                foreach (var rendu in instance.GetComponentsInChildren<Renderer>(true))
                    rendu.enabled = false;
            }
            return instance;
        }

        // Remplace la silhouette primitive du boss par le modèle importé sous son nom au catalogue (« boss »), comme pour un
        // ennemi : ses parties `Silhouette …` s'éteignent, le modèle a les pieds au bas du corps, et un boss caché (tombé)
        // garde son modèle caché.
        public static GameObject HabillerBoss(CorpsDuBoss boss, GameObject modele)
        {
            if (boss == null || modele == null) return null;
            for (int i = 0; i < boss.transform.childCount; i++)
            {
                var enfant = boss.transform.GetChild(i);
                if (enfant.name.StartsWith(PREFIXE_SILHOUETTE))
                    enfant.gameObject.SetActive(false);
            }

            float hauteur = boss.CorpsDuControleur != null ? boss.CorpsDuControleur.height : 0;
            var instance = PoserModele(boss.transform, modele, -hauteur * MOITIE);
            if (instance != null && !boss.Touchable)
            {
                foreach (var rendu in instance.GetComponentsInChildren<Renderer>(true))
                    rendu.enabled = false;
            }
            return instance;
        }

        // Choisit la variation suivante dans `clips` en ignorant les entrées nulles.
        public static AudioClip ChoisirClip(AudioClip[] clips, ref int curseur)
        {
            if (clips == null || clips.Length == 0) return null;
            for (int essai = 0; essai < clips.Length; essai++)
            {
                int i = (curseur + essai) % clips.Length;
                if (i < 0) i += clips.Length;
                if (clips[i] != null)
                {
                    curseur = (i + 1) % clips.Length;
                    return clips[i];
                }
            }
            return null;
        }

        static GameObject PoserModele(Transform parent, GameObject modele, float decalageY)
        {
            var existant = parent.Find(NOM_MODELE);
            if (existant != null)
            {
                if (Application.isPlaying) Destroy(existant.gameObject);
                else DestroyImmediate(existant.gameObject);
            }

            var instance = Instantiate(modele, parent, false);
            instance.name = NOM_MODELE;
            instance.transform.localPosition = new Vector3(0, decalageY, 0);
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
            {
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }
            return instance;
        }
    }
}
