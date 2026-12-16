using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// "E ile bak, sabit noktadan zoom" (Mert'in seçimi): oyuncu E'ye basınca kontrol alınır, kamera belirlenmiş
    /// iyi bir bakış noktasına (pencerenin önü gibi) süzülür ve hedefe yakınlaşır. Böylece oyuncunun nerede durduğu
    /// fark etmez, gösterilmesi gereken yer her seferinde tam görünür.
    /// </summary>
    public static class LookOut
    {
        /// <summary>Kontrolü alır, kamerayı viewPoint'e taşıyıp hedefe kilitler. Bırakmak için End çağrılır.</summary>
        public static void Begin(Vector3 viewPoint, Transform target, Vector3 offset, float zoom)
        {
            var player = Object.FindAnyObjectByType<FirstPersonController>();
            if (player != null) { player.canMove = false; player.canLook = false; }
            GameState.Busy = true;
            CinematicFocus.SetViewPoint(viewPoint);
            CinematicFocus.Hold(target, offset, zoom, 1.6f); // yavaş süzülme: ışınlanma gibi durmasın
        }

        /// <summary>Kamerayı oyuncuya geri verir ve kontrolü açar.</summary>
        public static IEnumerator End(float returnSeconds = 0.9f)
        {
            CinematicFocus.Release(1.4f);
            yield return new WaitForSeconds(returnSeconds);
            CinematicFocus.SetViewPoint(null);
            var player = Object.FindAnyObjectByType<FirstPersonController>();
            if (player != null) { player.canMove = true; player.canLook = true; }
            GameState.Busy = false;
        }

        /// <summary>Begin + bekle + End, tek seferde.</summary>
        public static IEnumerator Run(Vector3 viewPoint, Transform target, Vector3 offset, float zoom, float holdSeconds)
        {
            Begin(viewPoint, target, offset, zoom);
            yield return new WaitForSeconds(0.9f + holdSeconds);
            yield return End();
        }
    }
}
