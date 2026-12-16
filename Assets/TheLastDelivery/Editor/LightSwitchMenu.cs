using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TheLastDelivery.EditorTools
{
    /// <summary>
    /// Işık düğmelerini sahneye kalıcı olarak koyar. Sonra Scene görünümünde her düğme (LightSwitches altında)
    /// taşınıp döndürülebilir; Ctrl+S ile kaydedilir. Sahnede düğme varsa oyun kendi düğmelerini koymaz.
    /// </summary>
    public static class LightSwitchMenu
    {
        [MenuItem("The Last Delivery/Işık Düğmelerini Sahneye Koy")]
        static void Place()
        {
            if (Object.FindAnyObjectByType<LightSwitch>(FindObjectsInactive.Include) != null)
            {
                // Var olan düğmeler kurala göre (kapı kolu tarafı, koridor başı, banyo dışarıda) yerlerine taşınır.
                foreach (var sw in Object.FindObjectsByType<LightSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    Undo.RecordObject(sw.transform, "Işık düğmeleri");
                LightSwitch.SpawnAll();
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorUtility.DisplayDialog("Işık düğmeleri", "Düğmeler kurala göre yerlerine taşındı. Ctrl+S ile kaydet.", "Tamam");
                return;
            }
            LightSwitch.SpawnAll();
            var root = GameObject.Find("LightSwitches");
            if (root != null)
            {
                Undo.RegisterCreatedObjectUndo(root, "Işık düğmeleri");
                Selection.activeGameObject = root;
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }
    }
}
