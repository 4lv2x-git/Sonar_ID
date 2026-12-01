using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Stations;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Montaje del periscopio en el casco: mástil, cabeza y cámara cuelgan del
    /// `Submarine` de `Bootstrap` (el proxy), por encima del casco y a poca altura,
    /// en vez de estar dentro de la sala estática. El puesto de la sala de mandos
    /// se queda solo con el ocular, así que también rehace el interior.
    /// Es idempotente: reejecutarlo rehace la pieza sin duplicarla.
    /// Menú: SonarCrew > Periscopio > Montar en el casco.
    /// Entrada por lotes: -executeMethod SonarCrew.EditorTools.PeriscopeSetup.Setup
    /// </summary>
    public static class PeriscopeSetup
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string RigName = "Periscopio";
        private const string InteriorMaterialFolder = "Assets/Materials/Interior";

        /// <summary>Altura de la cabeza sobre el centro del casco: por encima, pero cerca.</summary>
        private const float HeadHeight = 1.9f;

        /// <summary>Arranque del mástil, dentro del casco.</summary>
        private const float MastBottom = 0.35f;

        [MenuItem("SonarCrew/Periscopio/Montar en el casco", false, 60)]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Periscopio] Sal del modo Play antes de montar la pieza.");
                return;
            }

            // El interior es un artefacto manual de A: aquí no se reconstruye. El
            // puesto de la sala de mandos ya es solo el ocular; el mástil y su
            // cámara se montan en el casco.
            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != BootstrapPath)
                scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find("Submarine");
            if (submarine == null)
            {
                Debug.LogError("[Periscopio] No hay un objeto 'Submarine' en Bootstrap. Abortado.");
                return;
            }

            Transform previous = submarine.transform.Find(RigName);
            if (previous != null)
                Object.DestroyImmediate(previous.gameObject);

            BuildRig(submarine);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            Debug.Log("[Periscopio] Montado sobre el casco a " + HeadHeight + " m del centro: mástil, " +
                      "cabeza y cámara cuelgan del proxy. El ocular queda en la sala de mandos.");
        }

        /// <summary>
        /// Comprueba el montaje sobre la escena abierta: la vista sale del casco, está
        /// por encima pero cerca, gira con el proxy y no ve el interior.
        /// Menú: SonarCrew > Periscopio > Validar montaje.
        /// </summary>
        [MenuItem("SonarCrew/Periscopio/Validar montaje", false, 61)]
        public static void Validate()
        {
            Checker result = RunChecks();
            Debug.Log("[Periscopio] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
                      " comprobaciones OK, " + result.Failures + " fallos.");
        }

        /// <summary>Validación para lote: sale con código 1 si algo falla.</summary>
        public static void RunBatchValidate()
        {
            Checker result = RunChecks();
            Debug.Log("[Periscopio] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
                      " comprobaciones OK, " + result.Failures + " fallos.");
            EditorApplication.Exit(result.Failures > 0 ? 1 : 0);
        }

        /// <summary>Cuenta comprobaciones: sin `out`, para poder usar el método local.</summary>
        private sealed class Checker
        {
            public int Checks;
            public int Failures;

            public void Check(bool condition, string description)
            {
                Checks++;
                if (condition)
                {
                    Debug.Log("[Periscopio][OK] " + description);
                    return;
                }

                Failures++;
                Debug.LogError("[Periscopio][FALLO] " + description);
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
            check.Check(rig != null, "el periscopio existe sobre el casco");
            if (rig == null) return check;

            PeriscopeRig periscope = rig.GetComponent<PeriscopeRig>();
            check.Check(periscope != null, "el periscopio tiene PeriscopeRig");
            check.Check(periscope != null && periscope.Head != null, "la cabeza del periscopio está cableada");
            Camera view = periscope != null ? periscope.ViewCamera : null;
            check.Check(view != null, "la cámara del periscopio está cableada");
            if (view == null) return check;

            float height = rig.position.y - submarine.transform.position.y;
            check.Check(height > 0.9f && height < 3f,
                "la cabeza está por encima del casco y no a mucha altura (" + height.ToString("0.00") + " m)");

            check.Check(rig.GetComponentsInChildren<Collider>(true).Length == 0,
                "el periscopio no tiene colliders: no empuja al casco");
            check.Check(!view.enabled, "la cámara está apagada hasta que alguien ocupa el puesto");

            int interior = LayerMask.GetMask("Interior");
            check.Check((view.cullingMask & interior) == 0, "la cámara del periscopio no ve el interior estático");

            // Montada en el casco: girar el proxy tiene que girar la vista.
            Quaternion proxyRotation = submarine.transform.rotation;
            Quaternion before = view.transform.rotation;
            submarine.transform.rotation = proxyRotation * Quaternion.Euler(0f, 30f, 0f);
            Quaternion after = view.transform.rotation;
            submarine.transform.rotation = proxyRotation;
            check.Check(Quaternion.Angle(before, after) > 20f, "la vista gira con el casco, no con la sala");

            // El interior estático ya no guarda ninguna cámara de periscopio.
            GameObject stationPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Station_Periscope.prefab");
            check.Check(stationPrefab != null &&
                        stationPrefab.GetComponentInChildren<Camera>(true) == null,
                "la sala de mandos solo tiene el ocular, sin cámara");

            return check;
        }

        private static void BuildRig(GameObject submarine)
        {
            Material body = LoadMaterial("StationBody");
            Material accent = LoadMaterial("StationAccent");
            Material screen = LoadMaterial("StationScreen");

            int hullLayer = LayerMask.NameToLayer("HullProxy");

            GameObject rig = new GameObject(RigName);
            rig.transform.SetParent(submarine.transform, false);
            rig.transform.localPosition = new Vector3(0f, HeadHeight, 0f);

            // Mástil fijo: sube desde dentro del casco hasta la cabeza.
            float mastHeight = HeadHeight - MastBottom;
            GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mast.name = "Mastil";
            mast.transform.SetParent(rig.transform, false);
            mast.transform.localPosition = new Vector3(0f, -mastHeight * 0.5f, 0f);
            mast.transform.localScale = new Vector3(0.12f, mastHeight * 0.5f, 0.12f);
            SetMaterial(mast, accent);
            Object.DestroyImmediate(mast.GetComponent<Collider>());

            // Cabeza: es lo único que gira con el mando de la estación.
            GameObject head = new GameObject("Cabeza");
            head.transform.SetParent(rig.transform, false);

            CreateBox(head.transform, "Optica", new Vector3(0f, 0f, 0.15f),
                new Vector3(0.45f, 0.28f, 0.5f), body);
            CreateBox(head.transform, "Lente", new Vector3(0f, 0f, 0.42f),
                new Vector3(0.26f, 0.16f, 0.06f), screen);
            GameObject cameraObject = new GameObject("CamaraPeriscopio", typeof(Camera));
            cameraObject.transform.SetParent(head.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 0f, 0.3f);
            Camera viewCamera = cameraObject.GetComponent<Camera>();
            viewCamera.enabled = false;
            viewCamera.fieldOfView = 50f;
            viewCamera.nearClipPlane = 0.05f;
            viewCamera.farClipPlane = 400f;
            viewCamera.cullingMask = LayerMask.GetMask("World", "Hazard");
            viewCamera.allowHDR = false;
            viewCamera.allowMSAA = false;

            PeriscopeRig periscope = rig.AddComponent<PeriscopeRig>();
            SerializedObject serialized = new SerializedObject(periscope);
            serialized.FindProperty("head").objectReferenceValue = head.transform;
            serialized.FindProperty("viewCamera").objectReferenceValue = viewCamera;
            serialized.FindProperty("worldMask.m_Bits").intValue = LayerMask.GetMask("World", "Hazard");
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Capa del casco: la vista no la dibuja y el sónar la ignora.
            if (hullLayer >= 0)
            {
                foreach (Transform child in rig.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = hullLayer;
            }

            if (accent == null || body == null || screen == null)
                Debug.LogWarning("[Periscopio] Faltan materiales del interior; revisa " + InteriorMaterialFolder + ".");

            // Nada de lo montado debe poder mover al casco.
            foreach (Collider collider in rig.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // La cabeza arranca mirando a proa, como el casco.
            periscope.SetLook(0f, 0f);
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
