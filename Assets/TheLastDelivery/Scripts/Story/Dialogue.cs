using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>Ethan'ın seçebileceği bir cevap ve karşı tarafın ona verdiği karşılık.</summary>
    public class DialogueChoice
    {
        /// <summary>Ethan'ın söylediği cümle. "..." ise susar (altyazı çıkmaz).</summary>
        public string text;
        /// <summary>Bu cevaptan sonra gelen satırlar (içinde yeni seçimler de olabilir).</summary>
        public List<DeliveryManager.Line> replies = new List<DeliveryManager.Line>();
        /// <summary>Seçilince NightDirector'a bayrak koyar (ileride hikâye bunu hatırlar).</summary>
        public string flag;

        public DialogueChoice(string text, string flag = null, params DeliveryManager.Line[] replies)
        {
            this.text = text;
            this.flag = flag;
            this.replies.AddRange(replies);
        }

        /// <summary>Kısa yazım: Say("Daniel", "...") karşılık satırı.</summary>
        public static DeliveryManager.Line Say(string speaker, string text) => new DeliveryManager.Line(speaker, text);
    }

    /// <summary>
    /// Yüz yüze ve telefonda konuşmaları oynatır. Sıra Ethan'ın cevabına gelince ekranda seçenekler çıkar,
    /// oyuncu 1/2/3 ile seçer; Ethan seçileni söyler, karşı taraf o cevaba göre devam eder.
    /// </summary>
    public static class Dialogue
    {
        public static IEnumerator Play(StoryHUD hud, List<DeliveryManager.Line> lines)
        {
            if (lines == null) yield break;
            foreach (var line in lines)
            {
                if (line.choices != null && line.choices.Length > 0)
                {
                    line.onStart?.Invoke();
                    if (hud == null) continue;
                    var texts = new string[line.choices.Length];
                    for (int i = 0; i < texts.Length; i++) texts[i] = line.choices[i].text;
                    yield return hud.Choose(texts);
                    var picked = line.choices[Mathf.Clamp(hud.ChoiceResult, 0, line.choices.Length - 1)];
                    if (!string.IsNullOrEmpty(picked.flag) && NightDirector.Instance != null) NightDirector.Instance.AddFlag(picked.flag);
                    if (picked.text.Trim('.', ' ').Length > 0) yield return hud.Say("Ethan", picked.text);
                    else yield return new WaitForSeconds(1.2f); // susmak da bir cevap
                    yield return Play(hud, picked.replies);
                    continue;
                }
                line.onStart?.Invoke();
                string text = line.textFn != null ? line.textFn() : line.text;
                if (hud != null) yield return hud.Say(line.speaker, text);
                else yield return new WaitForSeconds(2f);
            }
        }
    }
}
