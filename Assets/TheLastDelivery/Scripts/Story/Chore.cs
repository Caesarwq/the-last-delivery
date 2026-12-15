using System;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Evdeki küçük işler (ödev, bulaşık, TV, yatak...). Bir eşyanın etrafındaki görünmez kutuya konur.
    /// Aynı eşyada birden fazla iş olabilir (örneğin masa: 1. gece ödev, 3. gece oyun).
    /// İş sadece o gecenin görev listesinde varsa ve henüz yapılmadıysa görünür; yoksa E ipucu çıkmaz.
    /// </summary>
    public class Chore : MonoBehaviour, IInteractable
    {
        [Serializable]
        public class Task
        {
            [Tooltip("Görev kimliği; NightDirector'daki görev listesiyle aynı olmalı (örn. homework).")]
            public string objectiveId;
            [Tooltip("Ekranda görünen ipucu, örn. \"Do homework\".")]
            public string prompt = "Use";
            [Tooltip("Ekran kararınca ortada çıkan yazı.")]
            public string doingText;
            [Tooltip("Oyun saatini kaç dakika ileri alır.")]
            public float minutes = 15f;
            [Tooltip("Ekranın kaç saniye karanlık kalacağı. 0 ise kararmaz (anında olur).")]
            public float seconds = 1.5f;
            [Tooltip("Bu iş için önce bu bayrak gerekli (örn. çöp poşetini almış olmak).")]
            public string requiredFlag;
            [Tooltip("İş yapılınca bu bayrak açılır.")]
            public string setsFlag;
            [Tooltip("İş yapılınca görev tamamlanır mı? Hayır ise sadece bayrak açılır.")]
            public bool completesObjective = true;
            [Tooltip("Doluysa ekran kararmak yerine bu kâğıt not gösterilir.")]
            [TextArea(3, 10)] public string noteText;
        }

        public Task[] tasks = new Task[0];

        public Task CurrentTask
        {
            get
            {
                var director = NightDirector.Instance;
                if (director == null) return null;
                foreach (var task in tasks)
                    if (director.CanDo(task)) return task;
                return null;
            }
        }

        public string Prompt => CurrentTask?.prompt;

        public void Interact(Interactor interactor)
        {
            var task = CurrentTask;
            if (task != null) NightDirector.Instance.DoChore(task);
        }
    }
}
