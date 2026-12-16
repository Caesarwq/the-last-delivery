using System;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Bir işin tek adımı için etkileşim noktası (dolabı aç, bardağı al, musluğu aç...). Kodla kurulur.
    /// Prompt boşsa (adım sırası gelmediyse) Interactor onu atlar. E'ye basılınca use çağrılır.
    /// </summary>
    public class StepPoint : MonoBehaviour, IInteractable
    {
        public Func<string> prompt;
        public Action use;

        public string Prompt => GameState.InteractionBlocked || prompt == null ? null : prompt();

        public void Interact(Interactor interactor)
        {
            if (string.IsNullOrEmpty(Prompt)) return;
            use?.Invoke();
        }

        /// <summary>Verilen noktada, verilen boyutta tetik kutusu olan bir adım noktası kurar.</summary>
        public static StepPoint Create(string name, Transform parent, Vector3 worldPos, Vector3 size, Func<string> prompt, Action use)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = worldPos;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var step = go.AddComponent<StepPoint>();
            step.prompt = prompt;
            step.use = use;
            return step;
        }

        /// <summary>Var olan bir nesneye (collider'ı olmalı ya da eklenir) adım davranışı ekler.</summary>
        public static StepPoint Attach(GameObject target, Vector3 colliderSize, Func<string> prompt, Action use)
        {
            if (target.GetComponent<Collider>() == null)
            {
                var box = target.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = colliderSize;
            }
            var step = target.AddComponent<StepPoint>();
            step.prompt = prompt;
            step.use = use;
            return step;
        }
    }
}
