using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Karakter sesleri: altyazıdaki cümleyi anlaşılmaz bir mırıltı olarak seslendirir.
    /// Herkes konuşuyormuş gibi duyulur ama dil anlaşılmaz; ne dedikleri sadece altyazıda yazar.
    /// Her karakterin kendi hece seti var (Resources/TLDAudio/<ses>_mumble_*.ogg, tools/gen_audio.py):
    /// Ethan genç ve kısık, Daniel kalın ve yavaş, anne ve baba telefon hattından.
    /// Kelime ve noktalama aralarında durur, soru cümlesinde sonu yükselir, cümle sonunda alçalır.
    /// </summary>
    public class VoiceBabble : MonoBehaviour
    {
        public static VoiceBabble Instance { get; private set; }

        [Range(0f, 1f)] public float volume = 0.5f;
        [Tooltip("Daniel'in sesi ayrıca bu kadar yüksek (kapıda, dışarıdan konuşuyor).")]
        [Range(0f, 2f)] public float danielVolume = 1.1f;
        [Range(0f, 2f)] public float phoneVolume = 0.8f;

        class Voice
        {
            public AudioClip[] syllables;
            public AudioClip[] laughs;
            public float pitch = 1f, volume = 1f, pace = 1f;
        }

        readonly Dictionary<string, Voice> voices = new Dictionary<string, Voice>();
        AudioSource source;
        Coroutine speaking;
        float basePitch = 1f;
        string speakerKey = "";
        Coroutine unsmile;

        static bool IsLaugh(string word)
        {
            string w = word.Trim('.', ',', '!', '?', '*', ' ', '"').ToLowerInvariant();
            if (w == "laughs" || w == "chuckles") return true;
            if (w.Length < 2 || w == "he" || w == "eh" || w == "ah" || w == "aha") return false; // "he" zamiri gülme değil
            // ha, haha, heh, hehe, hah, ahaha...
            foreach (char c in w) if (c != 'h' && c != 'a' && c != 'e') return false;
            return w.Contains("h") && (w.Contains("a") || w.Contains("e"));
        }

        /// <summary>Daniel gülerken yüzü sırıtmaya geçer, sonra soğuk bakışa döner.</summary>
        void SmileDaniel(float seconds)
        {
            var face = FindAnyObjectByType<TheLastDelivery.Characters.DanielFace>();
            if (face == null) return;
            face.Set(TheLastDelivery.Characters.DanielFace.Expression.Smile);
            if (unsmile != null) StopCoroutine(unsmile);
            unsmile = StartCoroutine(Unsmile(face, seconds));
        }

        IEnumerator Unsmile(TheLastDelivery.Characters.DanielFace face, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (face != null) face.Set(TheLastDelivery.Characters.DanielFace.Expression.Cold);
            unsmile = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        /// <summary>Altyazıyla birlikte çağrılır. Sahnede yoksa kendini kurar.</summary>
        public static void Speak(string speaker, string line, float maxSeconds)
        {
            if (Instance == null)
            {
                var go = new GameObject("CharacterVoices");
                Instance = go.AddComponent<VoiceBabble>();
            }
            Instance.Say(speaker, line, maxSeconds);
        }

        void Awake()
        {
            Instance = this;
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        Voice GetVoice(string speaker)
        {
            string key = speaker.ToLowerInvariant();
            if (voices.TryGetValue(key, out var voice)) return voice;

            // Bilinen karakterler kendi setini kullanır; diğerleri (ileride eklenecekler) babanın/annenin sesini farklı perdeyle.
            string set = key;
            voice = new Voice();
            switch (key)
            {
                case "ethan": break;
                case "daniel": voice.volume = danielVolume; voice.pace = 1.12f; break;
                case "mom": case "dad": voice.volume = phoneVolume; break;
                default:
                    set = key.GetHashCode() % 2 == 0 ? "dad" : "mom";
                    voice.pitch = 0.9f + Mathf.Abs(key.GetHashCode() % 20) / 100f;
                    break;
            }
            var list = new List<AudioClip>();
            for (int i = 1; i <= 24; i++)
            {
                var clip = ProceduralSounds.Load(set + "_mumble_" + i);
                if (clip != null) list.Add(clip);
            }
            voice.syllables = list.ToArray();
            var laughList = new List<AudioClip>();
            for (int i = 1; i <= 6; i++)
            {
                var clip = ProceduralSounds.Load(set + "_laugh_" + i);
                if (clip != null) laughList.Add(clip);
            }
            voice.laughs = laughList.ToArray();
            voices[key] = voice;
            return voice;
        }

        public void Say(string speaker, string line, float maxSeconds)
        {
            // Yeni altyazı gelince önceki konuşma kesilir.
            if (speaking != null) StopCoroutine(speaking);
            speaking = null;
            source.Stop();
            if (string.IsNullOrEmpty(speaker) || string.IsNullOrEmpty(line)) return;
            var voice = GetVoice(speaker);
            if (voice.syllables == null || voice.syllables.Length == 0) return;
            speakerKey = speaker.ToLowerInvariant();
            speaking = StartCoroutine(SayRoutine(voice, line, maxSeconds));
        }

        IEnumerator SayRoutine(Voice voice, string line, float maxSeconds)
        {
            float elapsed = 0f;
            bool question = line.TrimEnd().EndsWith("?");
            string[] words = line.Split(' ');
            bool laughed = false;
            int last = -1;
            for (int w = 0; w < words.Length; w++)
            {
                string word = words[w];
                // "Haha", "Heh heh", "*laughs*": hece yerine gerçek gülme sesi (Daniel'inki yavaş ve ürkütücü).
                if (IsLaugh(word))
                {
                    if (laughed || voice.laughs == null || voice.laughs.Length == 0) continue;
                    laughed = true;
                    var laugh = voice.laughs[Random.Range(0, voice.laughs.Length)];
                    source.pitch = voice.pitch * Random.Range(0.97f, 1.03f);
                    source.PlayOneShot(laugh, volume * voice.volume * 1.1f);
                    if (speakerKey == "daniel") SmileDaniel(laugh.length + 1.2f);
                    elapsed += laugh.length;
                    yield return new WaitForSeconds(laugh.length * 0.95f);
                    continue;
                }
                int letters = 0;
                foreach (char c in word) if (char.IsLetter(c)) letters++;
                int count = letters == 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(letters / 3f), 1, 4);
                bool sentenceEnd = w == words.Length - 1 || word.EndsWith(".") || word.EndsWith("?") || word.EndsWith("!");
                for (int s = 0; s < count; s++)
                {
                    int pick = Random.Range(0, voice.syllables.Length);
                    if (pick == last) pick = (pick + 1) % voice.syllables.Length;
                    last = pick;
                    var clip = voice.syllables[pick];
                    float pitch = basePitch * voice.pitch * Random.Range(0.95f, 1.06f);
                    bool finalSyllable = sentenceEnd && s == count - 1;
                    if (finalSyllable) pitch *= question ? 1.12f : 0.9f;
                    source.pitch = pitch;
                    source.PlayOneShot(clip, volume * voice.volume * Random.Range(0.8f, 1f));
                    float wait = clip.length / pitch * Random.Range(0.72f, 0.9f) * voice.pace;
                    elapsed += wait;
                    if (elapsed > maxSeconds) yield break;
                    yield return new WaitForSeconds(wait);
                }
                // Kelime arası; virgül ve cümle sonunda daha uzun duraklama, "..." en uzun.
                float gap = Random.Range(0.03f, 0.07f);
                if (word.EndsWith(",")) gap = 0.2f;
                if (sentenceEnd) gap = 0.3f;
                if (word.Contains("...")) gap = 0.45f;
                elapsed += gap;
                if (elapsed > maxSeconds) yield break;
                yield return new WaitForSeconds(gap);
            }
            speaking = null;
        }
    }
}
