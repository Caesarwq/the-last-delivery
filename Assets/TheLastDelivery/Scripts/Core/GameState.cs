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

        /// <summary>Dünyadaki nesnelerle etkileşim şu an kapalı mı?</summary>
        public static bool InteractionBlocked => PhoneOpen || Peeking || Busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            PhoneOpen = false;
            Peeking = false;
            Busy = false;
        }
    }
}
