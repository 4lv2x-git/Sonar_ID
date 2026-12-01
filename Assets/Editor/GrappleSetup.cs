using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Stations;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Montaje del gancho recolector en el casco. Antes colgaba de la sala estática,
    /// que ahora vive fuera del mapa, así que el cable, la punta y su cámara cuelgan
    /// del `Submarine` de `Bootstrap`, por debajo del casco. La estación de la sala
    /// del gancho se queda solo con el cabestrante y manda en remoto, como el
    /// periscopio. Es idempotente: reejecutarlo rehace la pieza sin duplicarla.
    /// Menú: SonarCrew > Gancho > Montar en el casco.
    /// Entrada por lotes: -executeMethod SonarCrew.EditorTools.GrappleSetup.Setup
    /// </summary>
    public static class GrappleSetup
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string InteriorPath = "Assets/Scenes/SubmarineInterior.unity";
        private const string StationPrefabPath = "Assets/Prefabs/Station_Grapple.prefab";
        private const string RigName = "GanchoRecolector";
        private const string InteriorMaterialFolder = "Assets/Materials/Interior";

        /// <summary>Arranque del cable justo por debajo del casco (el casco mide 2 m de alto).</summary>
        private const float DropBelowHull = 1.05f;

        private const float MaxDepth = 7.5f;
        private const float WinchSpeed = 2.5f;
        private const float CaptureRadius = 1.2f;
        private const float CableWidth = 0.1f;

        /// <summary>Vista fija del gancho: a un lado del cable y por debajo del casco.</summary>
        private static readonly Vector3 CameraOffset = new Vector3(1.6f, -2.4f, 0f);

        /// <summary>Punto al que mira la cámara (marco del gancho): el cable y la punta.</summary>
        private static readonly Vector3 CameraTarget = new Vector3(0f, -5f, 0f);

        [MenuItem("SonarCrew/Gancho/Montar en el casco", false, 62)]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Gancho] Sal del modo Play antes de montar la pieza.");
                return;
            }

            // El interior es un artefacto manual de A: aquí no se reconstruye. La
            // estación del gancho ya vive en la escena y pierde el cable y la
            // cámara, que pasan a colgar del casco.
            RemoveInteriorRig();

            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != BootstrapPath)
                scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find("Submarine");
            if (submarine == null)
            {
                Debug.LogError("[Gancho] No hay un objeto 'Submarine' en Bootstrap. Abortado.");
                return;
            }

            Transform previous = submarine.transform.Find(RigName);
            if (previous != null)
                Object.DestroyImmediate(previous.gameObject);

            BuildRig(submarine);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            Debug.Log("[Gancho] Montado bajo el casco: cable, punta y cámara cuelgan del proxy a " +
                      DropBelowHull + " m del centro. La estación de la sala solo acciona el cabestrante.");
        }

        /// <summary>
        /// Quita del interior el aparejo del gancho que dibuja la herramienta del
        /// mapa de A (objeto `GanchoRecolector` con cable, punta y cámara): con la
        /// pieza en el casco habría dos ganchos y el de la sala ganaría el registro
        /// del localizador sin moverse con el submarino. La estación se queda.
        /// </summary>
        private static void RemoveInteriorRig()
        {
            Scene interior = SceneManager.GetSceneByPath(InteriorPath);
            bool opened = false;
            if (!interior.IsValid() || !interior.isLoaded)
            {
                interior = EditorSceneManager.OpenScene(InteriorPath, OpenSceneMode.Single);
                opened = true;
            }

            int removed = 0;
            foreach (GameObject root in interior.GetRootGameObjects())
            {
                foreach (GrappleHook hook in root.GetComponentsInChildren<GrappleHook>(true))
                {
                    if (hook == null) continue;
                    Debug.Log("[Gancho] Retirado el aparejo del interior ('" + hook.name + "'): " +
                              "el gancho cuelga del casco.");
                    Object.DestroyImmediate(hook.gameObject);
                    removed++;
                }
            }

            if (removed > 0)
            {
                EditorSceneManager.MarkSceneDirty(interior);
                EditorSceneManager.SaveScene(interior);
            }

            if (opened) EditorSceneManager.CloseScene(interior, true);
        }

        /// <summary>
        /// Comprueba el montaje en la escena abierta: el gancho cuelga del casco, su
        /// cámara viaja con él y la sala estática ya no guarda ninguno de los dos.
        /// Menú: SonarCrew > Gancho > Validar montaje.
        /// </summary>
        [MenuItem("SonarCrew/Gancho/Validar montaje", false, 63)]
        public static void Validate()
        {
            Checker result = RunChecks();
            Debug.Log("[Gancho] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
                      " comprobaciones OK, " + result.Failures + " fallos.");
        }

        /// <summary>Validación para lote: sale con código 1 si algo falla.</summary>
        public static void RunBatchValidate()
        {
            Checker result = RunChecks();
            Debug.Log("[Gancho] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
                      " comprobaciones OK, " + result.Failures + " fallos.");
            EditorApplication.Exit(result.Failures > 0 ? 1 : 0);
        }

        private sealed class Checker
        {
            public int Checks;
            public int Failures;

            public void Check(bool condition, string description)
            {
                Checks++;
                if (condition)
                {
                    Debug.Log("[Gancho][OK] " + description);
                    return;
                }

                Failures++;
                Debug.LogError("[Gancho][FALLO] " + description);
            }
        }

        private static Checker RunChecks()
        {
            Checker check = new Checker();

            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != BootstrapPath)
                scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find("Submarine");
            check.Check(submarine != null, "hay un objeto Submarine en Bootstrap");
            if (submarine == null) return check;

            Transform rig = submarine.transform.Find(RigName);
            check.Check(rig != null, "el gancho existe en el casco");
            if (rig == null) return check;

            GrappleHook hook = rig.GetComponent<GrappleHook>();
            check.Check(hook != null, "el gancho tiene GrappleHook");
            check.Check(rig.IsChildOf(submarine.transform), "el gancho cuelga del casco, no de la sala");
            check.Check(rig.localPosition.y < -0.5f,
                "el gancho arranca por debajo del casco (" + rig.localPosition.y.ToString("0.00") + " m)");

            check.Check(rig.GetComponentsInChildren<Collider>(true).Length == 0,
                "el gancho no tiene colliders: no empuja al casco");

            int hullLayer = LayerMask.NameToLayer("HullProxy");
            bool allHullLayer = true;
            foreach (Transform child in rig.GetComponentsInChildren<Transform>(true))
                if (child.gameObject.layer != hullLayer) allHullLayer = false;
            check.Check(allHullLayer, "todo el gancho está en la capa HullProxy: su cámara lo ve y el sónar lo ignora");

            Camera view = hook != null ? hook.ViewCamera : null;
            check.Check(view != null, "la cámara del gancho está cableada");
            if (view == null) return check;

            check.Check(view.transform.IsChildOf(rig), "la cámara cuelga del gancho");
            check.Check(!view.enabled, "la cámara está apagada hasta que alguien ocupa el puesto");

            int interior = LayerMask.GetMask("Interior");
            int hull = LayerMask.GetMask("HullProxy");
            int map = LayerMask.GetMask("World", "Hazard");
            check.Check((view.cullingMask & interior) == 0, "la cámara del gancho no ve el interior estático");
            check.Check((view.cullingMask & map) == map, "la cámara del gancho ve el mapa");
            check.Check((view.cullingMask & hull) == hull, "la cámara del gancho ve el cable y la punta");

            // Montada en el casco: al virar, la vista del gancho gira con él.
            Quaternion proxyRotation = submarine.transform.rotation;
            Quaternion before = view.transform.rotation;
            submarine.transform.rotation = proxyRotation * Quaternion.Euler(0f, 45f, 0f);
            Quaternion after = view.transform.rotation;
            submarine.transform.rotation = proxyRotation;
            check.Check(Quaternion.Angle(before, after) > 30f, "la vista del gancho gira con el casco");

            // El cabestrante mueve la punta de verdad.
            if (hook != null)
            {
                Transform head = rig.Find("Punta");
                Transform cable = rig.Find("Cable");
                check.Check(head != null && cable != null, "la punta y el cable están en el gancho");

                hook.SetDepth(hook.MaxDepth);
                float outDepth = head != null ? -head.localPosition.y : 0f;
                float cableLength = cable != null ? cable.localScale.y : 0f;
                check.Check(Mathf.Abs(outDepth - hook.MaxDepth) < 0.05f,
                    "al soltar cable la punta baja hasta " + hook.MaxDepth + " m (medido " + outDepth.ToString("0.00") + ")");
                check.Check(Mathf.Abs(cableLength - hook.MaxDepth) < 0.05f,
                    "el cable dibuja la profundidad (" + cableLength.ToString("0.00") + " m)");

                hook.SetDepth(0f);
                check.Check(head != null && Mathf.Abs(head.localPosition.y) < 0.01f, "al izar, la punta vuelve al casco");
            }

            CheckInteriorHasNoRig(check);
            CheckStationHasNoView(check);
            return check;
        }

        /// <summary>La sala estática ya no guarda el cable, la punta ni la cámara del gancho.</summary>
        private static void CheckInteriorHasNoRig(Checker check)
        {
            Scene interior = SceneManager.GetSceneByPath(InteriorPath);
            bool opened = false;
            if (!interior.IsValid() || !interior.isLoaded)
            {
                interior = EditorSceneManager.OpenScene(InteriorPath, OpenSceneMode.Additive);
                opened = true;
            }

            int hooks = 0;
            int cameras = 0;
            foreach (GameObject root in interior.GetRootGameObjects())
            {
                hooks += root.GetComponentsInChildren<GrappleHook>(true).Length;
                cameras += root.GetComponentsInChildren<Camera>(true).Length;
            }

            check.Check(hooks == 0, "la sala estática ya no guarda el gancho");
            check.Check(cameras == 0, "la sala estática ya no tiene la cámara del gancho");

            if (opened) EditorSceneManager.CloseScene(interior, true);
        }

        /// <summary>El puesto queda como mando en remoto: sin cámara y resolviendo el gancho por el localizador.</summary>
        private static void CheckStationHasNoView(Checker check)
        {
            GameObject station = AssetDatabase.LoadAssetAtPath<GameObject>(StationPrefabPath);
            check.Check(station != null, "existe el prefab de la estación del gancho");
            if (station == null) return;

            check.Check(station.GetComponentInChildren<Camera>(true) == null,
                "la estación del gancho no tiene cámara propia");

            GrappleStation grapple = station.GetComponent<GrappleStation>();
            check.Check(grapple != null, "el prefab tiene GrappleStation");
            if (grapple == null) return;

            SerializedObject serialized = new SerializedObject(grapple);
            SerializedProperty hook = serialized.FindProperty("hook");
            check.Check(hook != null && hook.objectReferenceValue == null,
                "la estación no cablea el gancho: lo resuelve por el ServiceLocator");
        }

        private static void BuildRig(GameObject submarine)
        {
            Material body = LoadMaterial("StationBody");
            Material accent = LoadMaterial("StationAccent");

            int hullLayer = LayerMask.NameToLayer("HullProxy");

            GameObject rig = new GameObject(RigName);
            rig.transform.SetParent(submarine.transform, false);
            rig.transform.localPosition = new Vector3(0f, -DropBelowHull, 0f);
            GrappleHook hook = rig.AddComponent<GrappleHook>();

            // Cable: cuelga del gancho y crece con la profundidad.
            GameObject cable = CreateBox(rig.transform, "Cable", new Vector3(0f, -MaxDepth * 0.5f, 0f),
                new Vector3(CableWidth, MaxDepth, CableWidth), accent);

            // Punta: el gancho mueve este transform y las púas cuelgan de él.
            GameObject head = new GameObject("Punta");
            head.transform.SetParent(rig.transform, false);
            head.transform.localPosition = new Vector3(0f, -MaxDepth, 0f);
            CreateBox(head.transform, "Garfio", new Vector3(0f, -0.05f, 0f), new Vector3(0.45f, 0.3f, 0.45f), body);
            CreateBox(head.transform, "PuaA", new Vector3(-0.28f, -0.32f, 0f), new Vector3(0.08f, 0.32f, 0.08f), accent)
                .transform.localRotation = Quaternion.Euler(0f, 0f, -25f);
            CreateBox(head.transform, "PuaB", new Vector3(0.28f, -0.32f, 0f), new Vector3(0.08f, 0.32f, 0.08f), accent)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 25f);

            // Vista fija del gancho: no la mueve el jugador, solo se enciende al ocupar el puesto.
            GameObject cameraObject = new GameObject("CamaraGancho", typeof(Camera));
            cameraObject.transform.SetParent(rig.transform, false);
            cameraObject.transform.localPosition = CameraOffset;
            cameraObject.transform.LookAt(rig.transform.TransformPoint(CameraTarget));
            Camera viewCamera = cameraObject.GetComponent<Camera>();
            viewCamera.enabled = false;
            viewCamera.fieldOfView = 70f;
            viewCamera.nearClipPlane = 0.05f;
            viewCamera.farClipPlane = 120f;
            viewCamera.cullingMask = LayerMask.GetMask("World", "Hazard", "HullProxy");
            viewCamera.allowHDR = false;
            viewCamera.allowMSAA = false;

            // El gancho no es física: los primitivos traen collider y no debe chocar.
            foreach (Collider collider in rig.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // Capa del casco: su cámara lo dibuja y el sónar lo ignora.
            if (hullLayer >= 0)
            {
                foreach (Transform child in rig.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = hullLayer;
            }

            SerializedObject serialized = new SerializedObject(hook);
            serialized.FindProperty("cable").objectReferenceValue = cable.transform;
            serialized.FindProperty("hookHead").objectReferenceValue = head.transform;
            serialized.FindProperty("viewCamera").objectReferenceValue = viewCamera;
            serialized.FindProperty("cableWidth").floatValue = CableWidth;
            serialized.FindProperty("maxDepth").floatValue = MaxDepth;
            serialized.FindProperty("winchSpeed").floatValue = WinchSpeed;
            serialized.FindProperty("captureRadius").floatValue = CaptureRadius;
            serialized.FindProperty("worldMask.m_Bits").intValue =
                LayerMask.GetMask("World", "Hazard", "HullProxy");
            serialized.ApplyModifiedPropertiesWithoutUndo();

            if (body == null || accent == null)
                Debug.LogWarning("[Gancho] Faltan materiales del interior; revisa " + InteriorMaterialFolder + ".");
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPosition, Vector3 size,
            Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPosition;
            box.transform.localScale = size;
            SetMaterial(box, material);
            Object.DestroyImmediate(box.GetComponent<Collider>());
            return box;
        }

        private static void SetMaterial(GameObject target, Material material)
        {
            if (material == null) return;
            Renderer renderer = target.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = material;
        }

        private static Material LoadMaterial(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(InteriorMaterialFolder + "/" + name + ".mat");
        }
    }
}
