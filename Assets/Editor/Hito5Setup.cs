using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Montaje del hito 5 (persona B): daño del casco, fugas, agua y reparación.
    /// Crea los dos ScriptableObject de balance, regenera el interior con los
    /// sistemas de integridad e inundación y sus puntos de fuga (`SubmarineInterior`,
    /// escena de B) y añade el `DamageSystem` al `Submarine` de `Bootstrap`, que es
    /// la cápsula que recibe las colisiones.
    /// Es idempotente: reejecutarlo rehace las piezas sin duplicarlas.
    /// Menú: SonarCrew > Hito 5 (persona B) > Montar escena.
    /// </summary>
    public static class Hito5Setup
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string DataFolder = "Assets/Data";
        private const string DamageConfigPath = DataFolder + "/DamageConfig.asset";
        private const string WaterConfigPath = DataFolder + "/WaterConfig.asset";

        [MenuItem("SonarCrew/Hito 5 (persona B)/Montar escena", false, 50)]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Hito 5] Sal del modo Play antes de montar la escena.");
                return;
            }

            DamageConfig damage = EnsureDamageConfig();
            EnsureWaterConfig();

            // El interior se reconstruye entero (salas, estaciones, integridad,
            // inundación y fugas) y se guarda aparte, sin tocar Bootstrap.
            SubmarineInteriorBuilder.BuildInterior();

            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != BootstrapPath)
                scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find("Submarine");
            if (submarine == null)
            {
                Debug.LogError("[Hito 5] No hay un objeto 'Submarine' en Bootstrap. Abortado.");
                return;
            }

            DamageSystem system = submarine.GetComponent<DamageSystem>();
            if (system == null)
                system = Undo.AddComponent<DamageSystem>(submarine);

            int interiorLayer = LayerMask.NameToLayer("Interior");
            int ignored = interiorLayer >= 0 ? 1 << interiorLayer : 0;
            system.Configure(damage, ignored);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            Debug.Log("[Hito 5] Montado: DamageSystem en el proxy, IntegrityState e Inundación en el interior, " +
                      "cinco puntos de fuga, agua visible y HUD de integridad. " +
                      "Config: " + DamageConfigPath + " y " + WaterConfigPath + ".");
        }

        /// <summary>Balance del daño: umbrales de impulso, guarda entre impactos y chapas.</summary>
        public static DamageConfig EnsureDamageConfig()
        {
            EnsureFolder(DataFolder);
            DamageConfig asset = AssetDatabase.LoadAssetAtPath<DamageConfig>(DamageConfigPath);
            if (asset != null) return asset;

            asset = ScriptableObject.CreateInstance<DamageConfig>();
            AssetDatabase.CreateAsset(asset, DamageConfigPath);
            AssetDatabase.SaveAssets();
            return asset;
        }

        /// <summary>Regla del agua: modo y ritmo de subida y bajada.</summary>
        public static WaterConfig EnsureWaterConfig()
        {
            EnsureFolder(DataFolder);
            WaterConfig asset = AssetDatabase.LoadAssetAtPath<WaterConfig>(WaterConfigPath);
            if (asset != null) return asset;

            asset = ScriptableObject.CreateInstance<WaterConfig>();
            AssetDatabase.CreateAsset(asset, WaterConfigPath);
            AssetDatabase.SaveAssets();
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
