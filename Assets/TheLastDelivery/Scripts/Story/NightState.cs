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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => Night = -1;
    }
}
