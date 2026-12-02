using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Relie automatiquement au lancement du jeu les assets enregistrés dans `CatalogueDesAssetsStudio`
    // (modèle 3D du héros, modèles d'ennemis par type, le boss sous son nom au catalogue, banques de sons de combat).
    //   - Si le catalogue est absent ou vide, rien n'est créé en scène et le jeu garde ses formes simples.
    //   - Les modèles 3D posés en enfant (`ModeleStudio`) n'ont aucun collider : toute collision et portée
    //     restent portées par le `CharacterController` d'origine.
    //   - Les rendus du héros et des ennemis gardent leur éclair blanc au coup reçu (`GetComponentsInChildren<Renderer>`).
    //   - Sur les ennemis, les formes simples d'origine (`Silhouette …`) sont désactivées afin que `Montrer(true)`
    //     ne les rallume jamais par-dessus le modèle importé.
    public sealed class HabilleurStudio : MonoBehaviour
    {
        public const string NOM_MODELE = "ModeleStudio";
        const string PREFIXE_SILHOUETTE = "Silhouette";
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public CatalogueDesAssetsStudio catalogue;

        readonly HashSet<int> habilles = new HashSet<int>();
        readonly Dictionary<string, int> indexVariations = new Dictionary<string, int>();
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
        }

        public void AppliquerDansLaScene()
        {
            if (catalogue == null) return;
            AppliquerAuHeros();
            AppliquerAuxEnnemis();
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
