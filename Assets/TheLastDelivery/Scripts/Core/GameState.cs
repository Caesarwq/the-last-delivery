using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Oyunun o anki genel durumu. Örneğin telefon açıkken E tuşu kapıyı değil telefondaki seçimi kullanır.
    /// </summary>
    public static class GameState
    {
        public static bool PhoneOpen;
        public static bool Peeking;
        /// <summary>Ara sahne, gece geçişi, not okuma veya bir iş yapılırken (ödev, TV...) true olur.</summary>
        public static bool Busy;
        /// <summary>Ethan yatağın altında veya dolapta saklanıyor.</summary>
        public static bool Hiding;
        /// <summary>Saklandığı yer (Daniel'in yapay zekâsı ileride buna bakacak).</summary>
        public static HideSpot HideSpot;

        /// <summary>Dünyadaki nesnelerle etkileşim şu an kapalı mı?</summary>
        public static bool InteractionBlocked => PhoneOpen || Peeking || Busy || Hiding;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            PhoneOpen = false;
            Peeking = false;
            Busy = false;
            Hiding = false;
            HideSpot = null;
        }
    }
}
