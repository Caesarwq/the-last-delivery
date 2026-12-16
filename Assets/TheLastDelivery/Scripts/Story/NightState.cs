using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Sahne yeniden yüklenince (gece değişince) kaybolmaması gereken bilgi: şu an kaçıncı gece.
    /// -1 = Play'e yeni basıldı; NightDirector'daki "Start Night" ayarı kullanılır.
    /// </summary>
    public static class NightState
    {
        public static int Night = -1;

        /// <summary>Oyuncunun diyaloglarda verdiği kararlar (örn. "told_alone"); geceler arası hatırlanır.</summary>
        public static readonly System.Collections.Generic.HashSet<string> Choices = new System.Collections.Generic.HashSet<string>();

        /// <summary>1. gece Daniel'e verilen puan (1-5); 0 = puan verilmedi. 2. gecede Daniel bundan bahseder.</summary>
        public static int DanielRating;

        /// <summary>Ethan'ın topladığı eşyalar/kanıtlar (örn. GiftSoda.ItemId); geceler arası hatırlanır.</summary>
        public static readonly System.Collections.Generic.HashSet<string> Items = new System.Collections.Generic.HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            Night = -1;
            DanielRating = 0;
            Choices.Clear();
            Items.Clear();
        }
    }
}
