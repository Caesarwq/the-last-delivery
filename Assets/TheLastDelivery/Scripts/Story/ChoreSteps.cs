using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ev işlerini tek E yerine adım adım yaptırır. Her işin bir adım zinciri var: önce küçük adımlar
    /// (bulaşık makinesini aç, çantadan defteri çıkar, kumandayı al...), sonra asıl iş (Chore), sonra kapanış adımları
    /// (makineyi kapat ve çalıştır, kumandayı bırak, çamaşırı odana götür). Görev zincir bitince tamamlanır.
    /// NightDirector: CanDo -> Allows, iş bitince OnChoreDone, F2 -> Skip.
    /// </summary>
    public class ChoreSteps : MonoBehaviour
    {
        class Entry
        {
            public string prompt;              // adım: ekranda görünen ipucu
            public Func<IEnumerator> act;      // adım: E'ye basınca oynayan hareket
            public StepPoint point;            // adım: etkileşim kutusu
            public Func<Chore.Task, bool> chore; // asıl iş: bu sıradayken hangi Chore görevine izin verilir
            public Func<bool> choreDone;
            public bool IsChore => chore != null;
        }

        class Chain
        {
            public string id;
            public readonly List<Entry> entries = new List<Entry>();
            public int index;
            public bool busy, finished, mainDone;
            public Action finish;              // F2: her şeyi son hâline getir
            public Entry Current => index < entries.Count ? entries[index] : null;
        }

        readonly Dictionary<string, Chain> chains = new Dictionary<string, Chain>();
        NightDirector director;
        Transform root;
        const float F1 = 3.0f, BF = -2.75f;

        public static ChoreSteps Ensure(NightDirector director)
        {
            var s = director.GetComponent<ChoreSteps>();
            if (s == null) s = director.gameObject.AddComponent<ChoreSteps>();
            s.director = director;
            return s;
        }

        void Start()
        {
            if (director == null) director = NightDirector.Instance;
            root = new GameObject("ChoreSteps").transform;
            if (director == null) return;
            if (director.IsTonight("homework")) BuildHomework();
            if (director.IsTonight("dishes")) BuildDishes();
            if (director.IsTonight("trash")) BuildTrash();
            if (director.IsTonight("tv")) BuildTv();
            if (director.IsTonight("laundry")) BuildLaundry();
        }

        // ---------------------------------------------------------------- NightDirector kancaları

        /// <summary>Bu Chore görevi şu an yapılabilir mi? Zincirde sırası gelmediyse hayır.</summary>
        public bool Allows(Chore.Task task)
        {
            if (task == null || !chains.TryGetValue(task.objectiveId, out var c) || c.finished) return true;
            var e = c.Current;
            return e != null && e.IsChore && !c.busy && e.chore(task);
        }

        /// <summary>Zinciri olan bir işin görevi zincir bitince tamamlanır: true dönerse NightDirector Complete çağırmaz.</summary>
        public bool HandlesCompletion(Chore.Task task)
        {
            if (task == null || !chains.TryGetValue(task.objectiveId, out var c) || c.finished) return false;
            if (task.completesObjective) c.mainDone = true;
            return true;
        }

        /// <summary>Asıl iş yapıldı mı (kapanış adımları kalmış olabilir)? Bekleyen eşyalar (kirli tabak, eldeki poşet) gizlenir.</summary>
        public bool MainDone(string id) => chains.TryGetValue(id, out var c) && (c.mainDone || c.finished);

        public void OnChoreStart(Chore.Task task)
        {
            if (task != null && task.objectiveId == "laundry" && laundryBasket != null) laundryBasket.gameObject.SetActive(false);
            if (task != null && task.objectiveId == "homework" && notebookOnDesk != null) notebookOnDesk.gameObject.SetActive(false);
        }

        public void OnChoreDone(Chore.Task task)
        {
            if (task == null || !chains.TryGetValue(task.objectiveId, out var c)) return;
            if (task.objectiveId == "homework" && notebookOnDesk != null) notebookOnDesk.gameObject.SetActive(false);
            if (task.objectiveId == "laundry" && task.completesObjective) StartCoroutine(PickUpFolded());
        }

        /// <summary>F2: işin bütün adımlarını atlar ve eşyaları son hâline getirir.</summary>
        public void Skip(string id)
        {
            if (!chains.TryGetValue(id, out var c) || c.finished) return;
            StopAllCoroutines();
            FirstPersonHands.ReleaseGrip();
            GameState.Busy = false;
            c.busy = false;
            c.finish?.Invoke();
            Finish(c);
        }

        void Update()
        {
            foreach (var c in chains.Values)
            {
                if (c.finished || c.busy) continue;
                var e = c.Current;
                if (e != null && e.IsChore && e.choreDone()) c.index++;
                if (c.Current == null) Finish(c);
            }
        }

        void Finish(Chain c)
        {
            if (c.finished) return;
            c.finished = true;
            c.index = c.entries.Count;
            foreach (var e in c.entries)
                if (e.point != null) Destroy(e.point.gameObject);
            director.CompleteFromSteps(c.id);
        }

        // ---------------------------------------------------------------- Zincir kurma

        Chain NewChain(string id)
        {
            var c = new Chain { id = id };
            chains[id] = c;
            return c;
        }

        void Step(Chain c, string prompt, Vector3 pos, Vector3 size, Func<IEnumerator> act)
        {
            var e = new Entry { prompt = prompt, act = act };
            e.point = StepPoint.Create("Step_" + c.id + "_" + c.entries.Count, root, pos, size,
                () => (!c.finished && !c.busy && c.Current == e && director.IsActiveObjective(c.id)) ? e.prompt : null,
                () => { if (c.Current == e && !c.busy) StartCoroutine(RunStep(c, e)); });
            c.entries.Add(e);
        }

        void Main(Chain c, Func<Chore.Task, bool> match, Func<bool> done)
        {
            c.entries.Add(new Entry { chore = match, choreDone = done });
        }

        IEnumerator RunStep(Chain c, Entry e)
        {
            c.busy = true;
            GameState.Busy = true;
            yield return e.act();
            GameState.Busy = false;
            c.busy = false;
            c.index++;
        }

        // ---------------------------------------------------------------- Ödev

        Transform backpack, notebookOnDesk;

        void BuildHomework()
        {
            var c = NewChain("homework");
            // Masanın solunda yerde okul çantası (Mert bu yeri beğendi).
            backpack = Box("Backpack", new Vector3(2.45f, F1 + 0.2f, 4.05f), new Vector3(0.32f, 0.4f, 0.2f), new Color(0.13f, 0.16f, 0.22f));
            Box("Backpack_Pocket", backpack.position + new Vector3(0f, -0.06f, -0.12f), new Vector3(0.26f, 0.18f, 0.05f), new Color(0.1f, 0.12f, 0.17f)).SetParent(backpack, true);
            Box("Backpack_Strap", backpack.position + new Vector3(0f, 0.22f, 0f), new Vector3(0.08f, 0.04f, 0.04f), new Color(0.08f, 0.08f, 0.1f)).SetParent(backpack, true);
            Vector3 deskSpot = new Vector3(3.25f, F1 + 0.765f, 3.93f);

            Step(c, "Take your notebook out of your backpack", backpack.position + Vector3.up * 0.05f, new Vector3(0.6f, 0.7f, 0.55f), () => TakeNotebook(deskSpot));
            Main(c, t => t.completesObjective, () => c.mainDone);
            Step(c, "Put your notebook back in your backpack", deskSpot + Vector3.up * 0.06f, new Vector3(0.5f, 0.15f, 0.4f), PutNotebookBack);
            c.finish = () => { if (notebookOnDesk != null) notebookOnDesk.gameObject.SetActive(false); };
        }

        IEnumerator TakeNotebook(Vector3 deskSpot)
        {
            FirstPersonHands.Reach(backpack.position + Vector3.up * 0.15f, -30f, 0.6f);
            Sound("hide_closet", backpack.position, 0.3f);
            yield return Wobble(backpack, 0.5f, 4f);
            notebookOnDesk = Box("Notebook", backpack.position + Vector3.up * 0.25f, new Vector3(0.34f, 0.008f, 0.24f), new Color(0.86f, 0.85f, 0.8f));
            yield return Move(notebookOnDesk, deskSpot, Quaternion.identity, 0.6f, 0.15f);
            Sound("click", deskSpot, 0.15f);
        }

        IEnumerator PutNotebookBack()
        {
            Vector3 deskSpot = new Vector3(3.25f, F1 + 0.765f, 3.93f);
            var nb = Box("Notebook", deskSpot, new Vector3(0.34f, 0.008f, 0.24f), new Color(0.86f, 0.85f, 0.8f));
            FirstPersonHands.Grip(nb, Vector3.zero, 0f);
            yield return Move(nb, backpack.position + Vector3.up * 0.22f, Quaternion.Euler(90f, 0f, 0f), 0.7f, 0.15f);
            yield return Move(nb, backpack.position + Vector3.up * 0.05f, Quaternion.Euler(90f, 0f, 0f), 0.3f, 0f);
            FirstPersonHands.ReleaseGrip();
            Destroy(nb.gameObject);
            Sound("hide_closet", backpack.position, 0.3f);
            yield return Wobble(backpack, 0.4f, 3f);
        }

        // ---------------------------------------------------------------- Bulaşık

        Transform dishDoor;
        AudioSource dishHum;

        void BuildDishes()
        {
            var c = NewChain("dishes");
            // Makinenin önüne menteşesi altta olan kapak: kapalıyken dik, açıkken yatay.
            var hinge = new GameObject("Dishwasher_Door").transform;
            hinge.SetParent(root, false);
            hinge.position = new Vector3(3.0f, 0.06f, 10.285f);
            var panel = Box("Panel", hinge.position + new Vector3(0f, 0.39f, -0.013f), new Vector3(0.58f, 0.78f, 0.025f), new Color(0.24f, 0.25f, 0.27f));
            panel.SetParent(hinge, true);
            var handle = Box("Handle", hinge.position + new Vector3(0f, 0.72f, -0.04f), new Vector3(0.4f, 0.02f, 0.02f), new Color(0.55f, 0.56f, 0.58f));
            handle.SetParent(hinge, true);
            dishDoor = hinge;
            // Builder'ın açık kapak bloğu artık gerekmez (kendi kapağımız açılıyor).
            foreach (var t in TasksOf("dishes"))
                foreach (var go in t.doingObjects)
                    if (go != null && go.name.StartsWith("Dishwasher_DoorOpen"))
                        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.enabled = false;

            Step(c, "Open the dishwasher", new Vector3(3.0f, 0.5f, 10.16f), new Vector3(0.62f, 0.8f, 0.26f), () => Door(dishDoor, -88f, 0.7f, new Vector3(3.0f, 0.78f, 10.25f)));
            Main(c, t => t.completesObjective, () => c.mainDone);
            Step(c, "Close the dishwasher", new Vector3(3.0f, 0.16f, 9.9f), new Vector3(0.64f, 0.3f, 0.7f), () => Door(dishDoor, 0f, 0.6f, new Vector3(3.0f, 0.2f, 9.65f)));
            Step(c, "Start the dishwasher", new Vector3(3.0f, 0.82f, 10.22f), new Vector3(0.6f, 0.12f, 0.2f), StartDishwasher);
            c.finish = () => { dishDoor.localRotation = Quaternion.identity; HumOn(); };
        }

        IEnumerator StartDishwasher()
        {
            FirstPersonHands.Reach(new Vector3(3.15f, 0.83f, 10.27f), 0f, 0.35f);
            yield return new WaitForSeconds(0.25f);
            Sound("click", dishDoor.position + Vector3.up * 0.8f, 0.4f);
            yield return new WaitForSeconds(0.2f);
            Sound("click", dishDoor.position + Vector3.up * 0.8f, 0.25f);
            HumOn();
            yield return new WaitForSeconds(0.4f);
        }

        void HumOn()
        {
            if (dishHum != null) return;
            var clip = ProceduralSounds.Load("water_run");
            if (clip == null) return;
            dishHum = new GameObject("DishwasherHum").AddComponent<AudioSource>();
            dishHum.transform.SetParent(root, false);
            dishHum.transform.position = new Vector3(3.0f, 0.4f, 10.5f);
            dishHum.clip = clip;
            dishHum.loop = true;
            dishHum.spatialBlend = 1f;
            dishHum.minDistance = 0.6f;
            dishHum.maxDistance = 7f;
            dishHum.pitch = 0.55f;
            dishHum.volume = 0.12f;
            dishHum.Play();
        }

        // ---------------------------------------------------------------- Çöp

        void BuildTrash()
        {
            var c = NewChain("trash");
            Vector3 bin = new Vector3(5.65f, 0.95f, 7.95f);
            Step(c, "Tie up the trash bag", bin, new Vector3(0.46f, 0.36f, 0.46f), TieBag);
            Main(c, t => t.setsFlag == "trashbag", () => director.HasFlag("trashbag"));
            Main(c, t => t.requiredFlag == "trashbag", () => c.mainDone);
            Step(c, "Put a new bag in the kitchen bin", bin, new Vector3(0.46f, 0.36f, 0.46f), NewBag);
            c.finish = () => { if (newBag == null) newBag = Box("Trash_NewBag", new Vector3(5.65f, 0.88f, 7.95f), new Vector3(0.36f, 0.015f, 0.36f), new Color(0.05f, 0.05f, 0.06f)); };
        }

        IEnumerator TieBag()
        {
            Vector3 p = new Vector3(5.65f, 0.95f, 7.95f);
            for (int i = 0; i < 2; i++)
            {
                FirstPersonHands.Reach(p + new Vector3(i == 0 ? -0.06f : 0.06f, 0f, 0f), i == 0 ? -40f : 40f, 0.35f);
                Sound("hide_closet", p, 0.25f);
                yield return new WaitForSeconds(0.6f);
            }
        }

        Transform newBag;

        IEnumerator NewBag()
        {
            Vector3 p = new Vector3(5.65f, 0.95f, 7.95f);
            FirstPersonHands.Reach(p, 0f, 0.5f);
            Sound("hide_closet", p, 0.3f);
            yield return new WaitForSeconds(0.35f);
            if (newBag == null) newBag = Box("Trash_NewBag", new Vector3(5.65f, 1.05f, 7.95f), new Vector3(0.36f, 0.015f, 0.36f), new Color(0.05f, 0.05f, 0.06f));
            yield return Move(newBag, new Vector3(5.65f, 0.88f, 7.95f), Quaternion.identity, 0.4f, 0f);
            Sound("hide_closet", p, 0.2f);
            yield return new WaitForSeconds(0.3f);
        }

        // ---------------------------------------------------------------- TV

        Transform remote;
        GameObject tvScreen;
        static readonly Vector3 RemoteSpot = new Vector3(-4.2f, 0.455f, 2.9f);
        static readonly Vector3 RemoteHold = new Vector3(0.16f, -0.2f, 0.38f);

        void BuildTv()
        {
            var c = NewChain("tv");
            remote = Box("TV_Remote", RemoteSpot, new Vector3(0.05f, 0.022f, 0.17f), new Color(0.06f, 0.06f, 0.07f));
            Box("TV_Remote_Button", RemoteSpot + new Vector3(0f, 0.013f, 0.06f), new Vector3(0.014f, 0.006f, 0.014f), new Color(0.6f, 0.1f, 0.1f)).SetParent(remote, true);
            Step(c, "Pick up the remote", RemoteSpot + Vector3.up * 0.05f, new Vector3(0.3f, 0.2f, 0.35f), TakeRemote);
            Step(c, "Turn on the TV", new Vector3(-5.45f, 0.96f, 3.0f), new Vector3(0.3f, 0.7f, 1.1f), TurnOnTv);
            Main(c, t => t.completesObjective, () => c.mainDone);
            Step(c, "Put the remote back on the coffee table", RemoteSpot + Vector3.up * 0.06f, new Vector3(0.7f, 0.25f, 1.2f), PutRemoteBack);
            c.finish = () =>
            {
                FirstPersonHands.ReleaseGrip();
                remote.SetParent(root, true);
                remote.SetPositionAndRotation(RemoteSpot, Quaternion.identity);
                director.SetTvOn(true);
                if (tvScreen != null) Destroy(tvScreen);
            };
        }

        IEnumerator TakeRemote()
        {
            FirstPersonHands.Reach(remote.position, 0f, 0.2f);
            yield return new WaitForSeconds(0.3f);
            var cam = Camera.main;
            if (cam == null) yield break;
            Sound("click", remote.position, 0.1f);
            FirstPersonHands.Grip(remote, new Vector3(0f, 0f, -0.04f), -10f);
            Vector3 p0 = remote.position;
            Quaternion r0 = remote.rotation;
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.5f);
                remote.SetPositionAndRotation(Vector3.Lerp(p0, cam.transform.TransformPoint(RemoteHold), k),
                    Quaternion.Slerp(r0, cam.transform.rotation * Quaternion.Euler(-15f, 0f, 0f), k));
                yield return null;
            }
            remote.SetParent(cam.transform, true);
            remote.localPosition = RemoteHold;
            remote.localRotation = Quaternion.Euler(-15f, 0f, 0f);
        }

        IEnumerator TurnOnTv()
        {
            // Kumanda TV'ye doğrultulur, tık.
            Quaternion r0 = remote.localRotation;
            for (float t = 0f; t < 0.25f; t += Time.deltaTime) { remote.localRotation = Quaternion.Slerp(r0, Quaternion.Euler(-35f, 0f, 0f), t / 0.25f); yield return null; }
            Sound("click", remote.position, 0.3f);
            yield return new WaitForSeconds(0.25f);
            director.SetTvOn(true);
            foreach (var t in TasksOf("tv"))
                foreach (var go in t.doneObjects)
                    if (go != null && tvScreen == null)
                    {
                        tvScreen = Instantiate(go, go.transform.parent);
                        tvScreen.name = "TV_On_Steps";
                        tvScreen.SetActive(true);
                    }
            for (float t = 0f; t < 0.25f; t += Time.deltaTime) { remote.localRotation = Quaternion.Slerp(Quaternion.Euler(-35f, 0f, 0f), Quaternion.Euler(-15f, 0f, 0f), t / 0.25f); yield return null; }
        }

        IEnumerator PutRemoteBack()
        {
            remote.SetParent(root, true);
            yield return Move(remote, RemoteSpot, Quaternion.identity, 0.6f, 0.08f);
            Sound("click", RemoteSpot, 0.1f);
            FirstPersonHands.ReleaseGrip();
            if (tvScreen != null) Destroy(tvScreen);
        }

        // ---------------------------------------------------------------- Çamaşır (bodrum)

        Transform laundryBasket, foldedStack;
        static readonly Vector3 CarryLocal = new Vector3(0f, -0.38f, 0.5f);
        static readonly Vector3 BedSpot = new Vector3(5.3f, F1 + 0.62f, 1.1f);

        void BuildLaundry()
        {
            var c = NewChain("laundry");
            laundryBasket = Box("Laundry_BasketEmpty", new Vector3(-2.55f, BF + 0.16f, 6.65f), new Vector3(0.5f, 0.32f, 0.36f), new Color(0.75f, 0.75f, 0.72f));
            Step(c, "Grab the laundry basket", laundryBasket.position, new Vector3(0.6f, 0.45f, 0.5f), TakeBasket);
            Main(c, t => t.completesObjective, () => c.mainDone);
            Step(c, "Put the clean laundry on your bed", BedSpot + Vector3.up * 0.1f, new Vector3(1.1f, 0.45f, 1.9f), PutLaundryOnBed);
            c.finish = () =>
            {
                if (laundryBasket != null) laundryBasket.gameObject.SetActive(false);
                HideBuilderFolded();
                if (foldedStack == null) foldedStack = FoldedStack();
                foldedStack.SetParent(root, true);
                foldedStack.SetPositionAndRotation(BedSpot, Quaternion.Euler(0f, 10f, 0f));
            };
        }

        IEnumerator TakeBasket()
        {
            FirstPersonHands.Reach(laundryBasket.position + Vector3.up * 0.15f, 0f, 0.3f);
            yield return new WaitForSeconds(0.3f);
            var cam = Camera.main;
            if (cam == null) yield break;
            Vector3 p0 = laundryBasket.position;
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.5f);
                laundryBasket.position = Vector3.Lerp(p0, cam.transform.TransformPoint(CarryLocal), k);
                yield return null;
            }
            laundryBasket.SetParent(cam.transform, true);
            laundryBasket.localPosition = CarryLocal;
            laundryBasket.localRotation = Quaternion.identity;
        }

        Transform FoldedStack()
        {
            var s = Box("Laundry_Stack", Vector3.zero, new Vector3(0.34f, 0.06f, 0.28f), new Color(0.2f, 0.27f, 0.4f));
            Box("Laundry_Stack2", new Vector3(0f, 0.06f, 0f), new Vector3(0.32f, 0.06f, 0.27f), new Color(0.8f, 0.8f, 0.78f)).SetParent(s, false);
            Box("Laundry_Stack3", new Vector3(0.01f, 0.115f, 0f), new Vector3(0.3f, 0.05f, 0.25f), new Color(0.35f, 0.36f, 0.38f)).SetParent(s, false);
            return s;
        }

        void HideBuilderFolded()
        {
            foreach (var t in TasksOf("laundry"))
                foreach (var go in t.doneObjects)
                    if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.enabled = false;
        }

        IEnumerator PickUpFolded()
        {
            HideBuilderFolded();
            var cam = Camera.main;
            if (cam == null) yield break;
            foldedStack = FoldedStack();
            foldedStack.SetParent(cam.transform, false);
            foldedStack.localPosition = CarryLocal + new Vector3(0f, -0.05f, 0f);
            foldedStack.localRotation = Quaternion.identity;
        }

        IEnumerator PutLaundryOnBed()
        {
            if (foldedStack == null) foldedStack = FoldedStack();
            foldedStack.SetParent(root, true);
            FirstPersonHands.Reach(BedSpot + Vector3.up * 0.1f, 0f, 0.4f);
            yield return Move(foldedStack, BedSpot, Quaternion.Euler(0f, 10f, 0f), 0.6f, 0.1f);
            Sound("hide_bed", BedSpot, 0.2f);
            yield return new WaitForSeconds(0.2f);
        }

        // ---------------------------------------------------------------- Yardımcılar

        static Material litTemplate;

        Transform Box(string name, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                var m = new Material(shader);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Smoothness", 0.15f);
                go.GetComponent<Renderer>().sharedMaterial = m;
            }
            // Ölçeği olan küpün çocukları da ölçeklenmesin diye kutu bir boş nesneye sarılır.
            var holder = new GameObject(name + "_Root").transform;
            holder.SetParent(root, false);
            holder.position = pos;
            go.transform.SetParent(holder, true);
            return holder;
        }

        static IEnumerable<Chore.Task> TasksOf(string id)
        {
            foreach (var chore in FindObjectsByType<Chore>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var t in chore.tasks)
                    if (t != null && t.objectiveId == id) yield return t;
        }

        static void Sound(string clipName, Vector3 at, float volume)
        {
            var clip = ProceduralSounds.Load(clipName);
            if (clip != null) AudioSource.PlayClipAtPoint(clip, at, volume);
        }

        /// <summary>Nesneyi bir yay çizerek (arc kadar yukarıdan) hedefe taşır.</summary>
        static IEnumerator Move(Transform t, Vector3 to, Quaternion toRot, float duration, float arc)
        {
            Vector3 p0 = t.position;
            Quaternion r0 = t.rotation;
            for (float k = 0f; k < duration; k += Time.deltaTime)
            {
                float s = Mathf.SmoothStep(0f, 1f, k / duration);
                t.SetPositionAndRotation(Vector3.Lerp(p0, to, s) + Vector3.up * Mathf.Sin(s * Mathf.PI) * arc, Quaternion.Slerp(r0, toRot, s));
                yield return null;
            }
            t.SetPositionAndRotation(to, toRot);
        }

        static IEnumerator Wobble(Transform t, float duration, float degrees)
        {
            Quaternion r0 = t.rotation;
            for (float k = 0f; k < duration; k += Time.deltaTime)
            {
                t.rotation = r0 * Quaternion.Euler(Mathf.Sin(k * 30f) * degrees * (1f - k / duration), 0f, 0f);
                yield return null;
            }
            t.rotation = r0;
        }

        /// <summary>Menteşeli kapak (bulaşık makinesi): el kulpa uzanır, kapak açılır ya da kapanır.</summary>
        static IEnumerator Door(Transform hinge, float toX, float duration, Vector3 handle)
        {
            FirstPersonHands.Reach(handle, 0f, duration * 0.8f);
            yield return new WaitForSeconds(0.2f);
            Sound("click", handle, 0.25f);
            Quaternion r0 = hinge.localRotation, r1 = Quaternion.Euler(toX, 0f, 0f);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                hinge.localRotation = Quaternion.Slerp(r0, r1, Mathf.SmoothStep(0f, 1f, t / duration));
                yield return null;
            }
            hinge.localRotation = r1;
            Sound("dish_clink_1", handle, 0.2f);
        }
    }
}
