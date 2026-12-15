using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kapı zili. Dışarıdaki zil düğmesine konur. Ses, evin içindeki "speaker" nesnesinden çıkar.
    /// Hikâye kodları Ring() ile zili çaldırır; oyuncu da düğmeye bakıp E ile çalabilir.
    /// </summary>
    public class Doorbell : MonoBehaviour, IInteractable
    {
        [Tooltip("Zil sesinin çıkacağı yer (evin içindeki hol). Boşsa bu nesnedeki AudioSource kullanılır.")]
        public AudioSource speaker;
        public AudioClip chime;

        public event System.Action Rang;

        public string Prompt => "Ring doorbell";

        public void Interact(Interactor interactor) => Ring();

        public void Ring()
        {
            AudioSource source = speaker != null ? speaker : GetComponent<AudioSource>();
            if (source != null) source.PlayOneShot(chime != null ? chime : ProceduralSounds.DingDong);
            Rang?.Invoke();
        }
    }
}
