using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Pulidos puntuales del mapa interior que no merecen regenerar nada
    /// (paso 3): ajustes aditivos sobre piezas concretas de la escena, con
    /// guardado incluido. Cada método se puede lanzar desde el menú o en lote
    /// con -executeMethod; son idempotentes (quitan la pieza anterior antes
    /// de poner la nueva).
    /// </summary>
    public static class InteriorMapPolish
    {
        private const string InteriorScenePath = "Assets/Scenes/SubmarineInterior.unity";

        [MenuItem("SonarCrew/Mapa interior (persona A)/5. Índice fijo del timón", false, 25)]
        public static void AddWheelIndex()
        {
            SceneAssetGuards();
            GameObject wheel = FindStation("Estacion_Wheel");
            if (wheel == null) return;

            // Idempotente: si ya hay índice de una pasada anterior, fuera.
            Transform previous = wheel.transform.Find("IndiceTimon");
            if (previous != null)
                Object.DestroyImmediate(previous.gameObject);

            // Cuña fija sobre el aro del volante (0,8 m de diámetro, centro en
            // y 1.32: el aro llega a 1.72). No cuelga del Volante: el índice
            // debe quedarse quieto mientras la rueda gira 220° con el timón.
            // Base oscura (contraste sobre el latón) y punta clara.
            GameObject holder = new GameObject("IndiceTimon");
            holder.transform.SetParent(wheel.transform, false);
            holder.transform.localPosition = new Vector3(0f, 1.78f, 0.30f);

            GameObject baseWedge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseWedge.name = "Base";
            baseWedge.transform.SetParent(holder.transform, false);
            baseWedge.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            baseWedge.transform.localScale = new Vector3(0.05f, 0.05f, 0.055f);
            MeshRenderer baseRenderer = baseWedge.GetComponent<MeshRenderer>();
            baseRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Interior/InteriorPlate_Bulkhead.mat");
            Object.DestroyImmediate(baseWedge.GetComponent<BoxCollider>());

            GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tip.name = "Punta";
            tip.transform.SetParent(holder.transform, false);
            tip.transform.localPosition = new Vector3(0f, -0.045f, 0f);
            tip.transform.localScale = new Vector3(0.018f, 0.018f, 0.05f);
            MeshRenderer tipRenderer = tip.GetComponent<MeshRenderer>();
            tipRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Interior/InteriorNeedle.mat");
            Object.DestroyImmediate(tip.GetComponent<BoxCollider>());

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log("[Paso 3] Índice fijo del timón añadido sobre el aro de Estacion_Wheel (0, 1.78, 0.30).");
        }

        [MenuItem("SonarCrew/Mapa interior (persona A)/6. Indicador de caña del timón", false, 26)]
        public static void AddWheelGauge()
        {
            SceneAssetGuards();
            GameObject wheel = FindStation("Estacion_Wheel");
            GameObject console = GameObject.Find("ConsolaProa");
            if (wheel == null || console == null) return;

            Transform needle = console.transform.Find("IndicadorTimon/Aguja");
            if (needle == null)
            {
                Debug.LogError("[Paso 3] No se encuentra ConsolaProa/IndicadorTimon/Aguja.");
                return;
            }

            // Cablear la aguja existente del indicador de caña: el WheelStation
            // la mueve con el timón (±60°).
            Stations.WheelStation station = wheel.GetComponent<Stations.WheelStation>();
            if (station == null)
            {
                Debug.LogError("[Paso 3] Estacion_Wheel no tiene WheelStation.");
                return;
            }
            SerializedObject serialized = new SerializedObject(station);
            SerializedProperty needleProperty = serialized.FindProperty("needleVisual");
            needleProperty.objectReferenceValue = needle;
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(station);

            // Topes L/R a ±60° sobre la esfera del indicador (radio de las
            // marcas: 0.1312 m, plano z 0.045).
            Transform indicator = console.transform.Find("IndicadorTimon");
            Transform previous = indicator != null ? indicator.Find("TopeCana") : null;
            if (previous != null)
                Object.DestroyImmediate(previous.gameObject);

            GameObject stops = new GameObject("TopeCana");
            stops.transform.SetParent(indicator, false);
            const float radius = 0.1312f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float radians = sign * 60f * Mathf.Deg2Rad;
                GameObject stop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stop.name = sign < 0 ? "TopeBabor" : "TopeEstribor";
                stop.transform.SetParent(stops.transform, false);
                stop.transform.localPosition = new Vector3(
                    Mathf.Sin(radians) * radius, Mathf.Cos(radians) * radius, 0.045f);
                stop.transform.localScale = new Vector3(0.014f, 0.014f, 0.008f);
                MeshRenderer stopRenderer = stop.GetComponent<MeshRenderer>();
                stopRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/Materials/Interior/InteriorPlate_Bulkhead.mat");
                Object.DestroyImmediate(stop.GetComponent<BoxCollider>());
            }

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log("[Paso 3] Aguja del indicador de caña cableada al timón y topes a ±60° añadidos.");
        }

        [MenuItem("SonarCrew/Mapa interior (persona A)/7. Palé de información", false, 27)]
        public static void FixPalletInformacion()
        {
            SceneAssetGuards();
            GameObject pallet = GameObject.Find("PaleProa");
            if (pallet == null)
            {
                Debug.LogError("[Paso 3] No se encuentra PaleProa en " + InteriorScenePath + ".");
                return;
            }

            // Los colliders del FBX están desalineados con la malla (pivote
            // desplazado y a la altura de la cintura): muro invisible en el
            // corredor. Para el clutter de la sala sobra colisión: fuera. La
            // posición no se toca: la de la vestimenta es la canónica.
            Collider[] colliders = pallet.GetComponentsInChildren<Collider>(true);
            for (int i = colliders.Length - 1; i >= 0; i--)
                Object.DestroyImmediate(colliders[i]);

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log("[Paso 3] PaleProa: " + colliders.Length + " colliders eliminados; posición intacta en " +
                      pallet.transform.position.ToString("F2") + ".");
        }

        [MenuItem("SonarCrew/Mapa interior (persona A)/8. Cámara del gancho mirando a la punta", false, 28)]
        public static void FixHookCameraAim()
        {
            SceneAssetGuards();
            GameObject hookRoot = FindStation("GanchoRecolector");
            Transform camera = hookRoot != null ? hookRoot.transform.Find("CamaraGancho") : null;
            if (hookRoot == null || camera == null)
            {
                Debug.LogError("[Paso 3] No se encuentra GanchoRecolector/CamaraGancho en " +
                               InteriorScenePath + ".");
                return;
            }

            // Apuntar la cámara al cabezal con el cable a tope. La pose que
            // había (quaternion e hint escritos a mano) componía el pitch
            // alrededor del X MUNDIAL después del yaw y miraba 40,5° hacia
            // abajo-atrás-izquierda, no a la punta. LookRotation cierra toda
            // esa clase de errores de signo/orden. Idempotente: la geometría
            // no cambia entre pasadas.
            Stations.GrappleHook hook = hookRoot.GetComponent<Stations.GrappleHook>();
            float maxDepth = 7.5f;
            if (hook != null)
            {
                SerializedObject serialized = new SerializedObject(hook);
                SerializedProperty depthProperty = serialized.FindProperty("maxDepth");
                if (depthProperty != null)
                    maxDepth = depthProperty.floatValue;
            }

            Vector3 headAtMaxDepth = hookRoot.transform.position + Vector3.down * maxDepth;
            camera.rotation = Quaternion.LookRotation(headAtMaxDepth - camera.position, Vector3.up);

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log("[Paso 3] CamaraGancho re-apuntada con LookRotation al cabezal a tope en " +
                      headAtMaxDepth.ToString("F2") + " (maxDepth " + maxDepth.ToString("0.0") +
                      " m). La rotación vive en la escena; no en el código de captura.");
        }

        private static void SceneAssetGuards()
        {
            EditorSceneManager.OpenScene(InteriorScenePath, OpenSceneMode.Single);
        }

        private static GameObject FindStation(string stationName)
        {
            foreach (GameObject go in Object.FindObjectsByType<GameObject>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (go.name == stationName)
                    return go;
            }
            Debug.LogError("[Paso 3] No se encuentra " + stationName + " en " + InteriorScenePath + ".");
            return null;
        }
    }
}
