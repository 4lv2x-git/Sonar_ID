using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Puesta en marcha del mapa para jugar y chocar. El mapa se carga de forma
    /// aditiva, como el interior, y **es estático**: solo se mueve el casco. Para
    /// que la sala estática no quede en medio del mapa se coloca el mapa entero en
    /// un lateral, fuera del perímetro jugable, y el casco se mueve con él
    /// conservando su coordenada de diseño. También retira el mundo de prueba del
    /// hito 1 (`WorldPlaceholder`), que se solapaba con el mapa real.
    /// Es idempotente: reejecutarlo deja las mismas poses.
    /// Menú: SonarCrew > Mapa > Habilitar para jugar.
    /// Entrada por lotes: -executeMethod SonarCrew.EditorTools.MapPlaySetup.Setup
    /// </summary>
    public static class MapPlaySetup
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string MapSceneName = "OceanMap";
        private const string MapScenePath = "Assets/Scenes/OceanMap.unity";
        private const string MapRootName = "MapRoot";
        private const string WorldRootName = "WorldRoot";
        private const string PlaceholderName = "WorldPlaceholder";
        private const string SubmarineName = "Submarine";

        /// <summary>
        /// Aparte lateral del mapa respecto del origen, donde vive la sala estática:
        /// el terreno del mapa ocupa ±400 m desde su raíz, así que con 600 m la sala
        /// queda fuera del perímetro y del terreno.
        /// </summary>
        private static readonly Vector3 LateralOffset = new Vector3(600f, 0f, 0f);

        [MenuItem("SonarCrew/Mapa/Habilitar para jugar", false, 70)]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Mapa] Sal del modo Play antes de cambiar la escena.");
                return;
            }

            EnsureInBuildSettings();

            Scene bootstrap = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find(SubmarineName);
            if (submarine == null)
            {
                Debug.LogError("[Mapa] No hay un objeto '" + SubmarineName + "' en Bootstrap. Abortado.");
                return;
            }

            RemoveWorldPlaceholder();

            Scene mapScene = EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Additive);
            Transform mapRoot = FindRoot(mapScene, MapRootName);
            if (mapRoot == null)
            {
                Debug.LogError("[Mapa] La escena del mapa no tiene una raíz '" + MapRootName + "'. Abortado.");
                return;
            }

            // Colocación lateral conservando la coordenada de diseño del casco:
            // diseño = posición del casco − posición de la raíz del mapa.
            Vector3 target = OceanMapSetup.SpawnPose + LateralOffset;
            Vector3 design = DesignOf(submarine.transform.position, mapRoot.position, target);
            mapRoot.position = target;
            submarine.transform.position = target + design;

            EditorSceneManager.MarkSceneDirty(mapScene);
            EditorSceneManager.SaveScene(mapScene);
            EditorSceneManager.CloseScene(mapScene, true);

            GameFlow flow = Object.FindFirstObjectByType<GameFlow>();
            if (flow == null)
            {
                Debug.LogError("[Mapa] No hay GameFlow en Bootstrap. Abortado.");
                return;
            }

            SerializedObject serialized = new SerializedObject(flow);
            serialized.FindProperty("mapSceneName").stringValue = MapSceneName;
            serialized.FindProperty("loadMapOnStart").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(bootstrap);
            EditorSceneManager.SaveScene(bootstrap);
            AssetDatabase.SaveAssets();

            Debug.Log("[Mapa] '" + MapSceneName + "' activo en Build Settings y cargado de forma aditiva " +
                      "junto al interior. El mapa es estático y queda en el lateral " + target +
                      " (sala estática en el origen); el casco arranca en " + submarine.transform.position +
                      " con diseño " + design + ".");
        }

        private static void RemoveWorldPlaceholder()
        {
            GameObject worldRoot = GameObject.Find(WorldRootName);
            if (worldRoot == null) return;

            Transform placeholder = worldRoot.transform.Find(PlaceholderName);
            if (placeholder == null) return;

            Object.DestroyImmediate(placeholder.gameObject);
            Debug.Log("[Mapa] Retirado '" + PlaceholderName + "': el mundo de prueba del hito 1 se " +
                      "solapaba con el mapa real.");
        }

        /// <summary>
        /// Coordenada de diseño del casco, es decir, la que tenía antes de apartar
        /// el mapa. El caso normal es leerla del casco y de la raíz del mapa, pero
        /// si la escena del mapa se regeneró (vuelve a su pose de aparejo) mientras
        /// el casco ya estaba desplazado, el diseño se recupera descontando el
        /// desfase lateral: así reejecutar la herramienta no duplica los 600 m.
        /// </summary>
        private static Vector3 DesignOf(Vector3 hull, Vector3 mapRoot, Vector3 target)
        {
            Vector3 design = hull - mapRoot;
            if ((mapRoot - OceanMapSetup.SpawnPose).magnitude > 1f) return design;
            if (Mathf.Abs(design.x) < LateralOffset.magnitude * 0.5f) return design;

            Vector3 recovered = hull - target;
            Debug.Log("[Mapa] El mapa vuelve a su pose de aparejo y el casco ya estaba desplazado: " +
                      "se conserva el diseño " + recovered + " en vez de " + design + ".");
            return recovered;
        }

        private static Transform FindRoot(Scene scene, string name)
        {
            if (!scene.IsValid()) return null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == name) return root.transform;
            return null;
        }

        private static void EnsureInBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes =
                new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);

            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path != MapScenePath) continue;
                if (!scenes[i].enabled)
                {
                    scenes[i] = new EditorBuildSettingsScene(MapScenePath, true);
                    EditorBuildSettings.scenes = scenes.ToArray();
                }
                return;
            }

            scenes.Add(new EditorBuildSettingsScene(MapScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[Mapa] '" + MapScenePath + "' añadido a Build Settings.");
        }
    }
}
