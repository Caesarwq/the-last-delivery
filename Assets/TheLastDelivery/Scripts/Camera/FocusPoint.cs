using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Dikkat çekilmesi gereken şey (Daniel, arabası...). Oyuncu perdeyi aralayıp ya da kapı deliğinden bakarken
    /// bu nokta görüş alanına girince kamera bir an ona yakınlaşır (CinematicFocus).
    /// </summary>
    public class FocusPoint : MonoBehaviour
    {
        public static readonly List<FocusPoint> All = new List<FocusPoint>();

        [Tooltip("Objenin kökünden bakılacak noktaya fark (Daniel için baş hizası).")]
        public Vector3 offset = new Vector3(0f, 1.7f, 0f);
        [Tooltip("Yakınlaşınca görüş açısı bu oranla daralır (0.4 = çok yakın).")]
        [Range(0.2f, 1f)] public float zoom = 0.45f;

        Renderer firstRenderer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        public Vector3 Point => transform.position + offset;

        /// <summary>Görünür mü (Daniel ve araba gizlenince renderer'ları kapanır).</summary>
        public bool Available
        {
            get
            {
                if (!isActiveAndEnabled) return false;
                if (firstRenderer == null) firstRenderer = GetComponentInChildren<Renderer>(true);
                return firstRenderer == null || firstRenderer.enabled;
            }
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
    }
}
