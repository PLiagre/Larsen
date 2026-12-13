using UnityEngine;

namespace Larsen
{
    // La famille du mixage des sources audio de son objet : une famille par objet. Toute source du jeu se fabrique ou se
    // range par lui (`Ranger`, `Ajouter`) : son objet porte la famille, et la source prend le niveau de la famille, lu
    // dans les réglages livrés (`ReglagesDuMixage`) au moment où elle se range. Une source qui ne passe pas par lui n'a
    // pas de famille, et cela se voit. Sans réglages livrés, la source garde son volume, et le journal le dit une fois.
    // Un objet déjà rangé dans une autre famille ne change pas de famille : c'est dit au journal, et la source n'est pas
    // touchée.
    public sealed class SourceDuMixage : MonoBehaviour
    {
        public const string PHRASE_SANS_REGLAGES = "MIXAGE : les réglages du mixage manquent dans Resources (" + ReglagesDuMixage.NOM_RESSOURCE + ") ; les sources gardent leur volume";

        [SerializeField] FamilleDuSon famille;

        // Les réglages manquants déjà dits au journal.
        static bool sansReglagesDit;

        public FamilleDuSon Famille => famille;

        // La source de `objet`, ajoutée s'il n'en a pas, rangée dans `famille`.
        public static AudioSource Ranger(GameObject objet, FamilleDuSon famille)
        {
            var source = objet.GetComponent<AudioSource>();
            if (source == null) source = objet.AddComponent<AudioSource>();
            Ranger(source, famille);
            return source;
        }

        // Une source de plus sur `objet`, rangée dans `famille` : la réserve d'un objet qui fait partir plusieurs sons
        // ensemble.
        public static AudioSource Ajouter(GameObject objet, FamilleDuSon famille)
        {
            var source = objet.AddComponent<AudioSource>();
            Ranger(source, famille);
            return source;
        }

        // Range `source` dans `famille` : elle ne joue pas à l'éveil, son objet porte la famille, et elle prend le niveau de
        // la famille.
        public static void Ranger(AudioSource source, FamilleDuSon famille)
        {
            source.playOnAwake = false;
            var rangement = source.GetComponent<SourceDuMixage>();
            if (rangement == null)
            {
                rangement = source.gameObject.AddComponent<SourceDuMixage>();
                rangement.famille = famille;
            }
            else if (rangement.famille != famille)
            {
                Debug.LogError("MIXAGE : " + source.name + " est rangé dans la famille " + rangement.famille + " ; une source n'y joue pas la famille " + famille);
                return;
            }
            var reglages = ReglagesDuMixage.Livres();
            if (reglages == null)
            {
                if (!sansReglagesDit) Debug.LogError(PHRASE_SANS_REGLAGES);
                sansReglagesDit = true;
                return;
            }
            source.volume = reglages.Niveau(famille);
        }
    }
}
