using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Stations;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Cámara fija de proa: mira al frente desde el propio casco y no la mueve el
    /// jugador. Sirve para pilotar (y probar colisiones y daños) mientras se
    /// maniobran las palancas o el timón: cada una de esas estaciones se la cede a
    /// su ocupante, como el periscopio y el gancho hacen con sus cámaras.
    /// Es <b>temporal</b>: cuando el hito esté cerrado se borra esta herramienta,
    /// la pieza del casco y las llamadas que la encienden desde las estaciones.
    /// Es idempotente: reejecutarlo rehace la pieza sin duplicarla.
    /// Menú: SonarCrew > Cámara de proa > Montar en el casco.
    /// Entrada por lotes: -executeMethod SonarCrew.EditorTools.BowSetup.Setup
    /// </summary>
    public static class BowSetup
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string RigName = "CamaraProa";

        private const string LeversPrefabPath = "Assets/Prefabs/Station_Levers.prefab";
        private const string WheelPrefabPath = "Assets/Prefabs/Station_Wheel.prefab";

        /// <summary>Delante y por encima del centro del casco (el casco mide 2 m de alto y 1 de ancho).</summary>
        private static readonly Vector3 RigOffset = new Vector3(0f, 0.35f, 1.1f);

        private const float FieldOfView = 65f;
        private const float MapTimeout = 90f;

        [MenuItem("SonarCrew/Cámara de proa/Montar en el casco", false, 64)]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Proa] Sal del modo Play antes de montar la cámara.");
                return;
            }

            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != BootstrapPath)
                scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find("Submarine");
            if (submarine == null)
            {
                Debug.LogError("[Proa] No hay un objeto 'Submarine' en Bootstrap. Abortado.");
                return;
            }

            Transform previous = submarine.transform.Find(RigName);
            if (previous != null)
                Object.DestroyImmediate(previous.gameObject);

            BuildRig(submarine);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            Debug.Log("[Proa] Cámara fija montada delante del casco, a " + RigOffset +
                      " m del centro y mirando a proa. Las palancas y el timón se la ceden a su ocupante.");
        }

        /// <summary>
        /// Comprueba el montaje en la escena abierta: la cámara cuelga del casco,
        /// mira al frente, no ve interior ni casco y arranca apagada.
        /// Menú: SonarCrew > Cámara de proa > Validar montaje.
        /// </summary>
        [MenuItem("SonarCrew/Cámara de proa/Validar montaje", false, 65)]
        public static void Validate()
        {
            Checker result = RunChecks();
            Debug.Log("[Proa] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
                      " comprobaciones OK, " + result.Failures + " fallos.");
        }

        /// <summary>Validación para lote de la parte estática: sale con código 1 si algo falla.</summary>
        public static void RunBatchValidate()
        {
            Checker result = RunChecks();
            Debug.Log("[Proa] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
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
                    Debug.Log("[Proa][OK] " + description);
                    return;
                }

                Failures++;
                Debug.LogError("[Proa][FALLO] " + description);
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
            check.Check(rig != null, "la cámara de proa existe en el casco");
            if (rig == null) return check;

            BowViewRig bow = rig.GetComponent<BowViewRig>();
            check.Check(bow != null, "la cámara de proa tiene BowViewRig");

            Camera view = bow != null ? bow.ViewCamera : null;
            check.Check(view != null, "la cámara está cableada");
            if (view == null) return check;

            check.Check(rig.localPosition.z > 0.5f,
                "la cámara va delante del casco (" + rig.localPosition.z.ToString("0.00") + " m)");
            float forwardness = Vector3.Dot(view.transform.forward, submarine.transform.forward);
            check.Check(forwardness > 0.95f, "la cámara mira a proa (" + forwardness.ToString("0.00") + ")");
            check.Check(!view.enabled, "la cámara está apagada hasta que alguien ocupa un puesto de mando");

            int interior = LayerMask.GetMask("Interior");
            int hull = LayerMask.GetMask("HullProxy");
            int map = LayerMask.GetMask("World", "Hazard");
            check.Check((view.cullingMask & interior) == 0, "no dibuja el interior estático");
            check.Check((view.cullingMask & hull) == 0, "no dibuja el propio casco ni sus piezas");
            check.Check((view.cullingMask & map) == map, "dibuja el mapa y sus hazards");

            // Montada en el casco: al virar, la vista gira con él.
            Quaternion proxyRotation = submarine.transform.rotation;
            Quaternion before = view.transform.rotation;
            submarine.transform.rotation = proxyRotation * Quaternion.Euler(0f, 45f, 0f);
            Quaternion after = view.transform.rotation;
            submarine.transform.rotation = proxyRotation;
            check.Check(Quaternion.Angle(before, after) > 30f, "la vista gira con el casco");

            CheckStationHasNoCamera(check, LeversPrefabPath, "palancas");
            CheckStationHasNoCamera(check, WheelPrefabPath, "timón");
            return check;
        }

        private static void CheckStationHasNoCamera(Checker check, string path, string label)
        {
            GameObject station = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            check.Check(station != null, "existe el prefab de la estación de " + label);
            if (station == null) return;

            check.Check(station.GetComponentInChildren<Camera>(true) == null,
                "la estación de " + label + " no tiene cámara propia: usa la de proa");
        }

        private static void BuildRig(GameObject submarine)
        {
            GameObject rig = new GameObject(RigName);
            rig.transform.SetParent(submarine.transform, false);
            rig.transform.localPosition = RigOffset;
            rig.transform.localRotation = Quaternion.identity;

            GameObject cameraObject = new GameObject("CamaraFija", typeof(Camera));
            cameraObject.transform.SetParent(rig.transform, false);
            cameraObject.transform.localPosition = Vector3.zero;
            cameraObject.transform.localRotation = Quaternion.identity;

            Camera view = cameraObject.GetComponent<Camera>();
            view.enabled = false;
            view.fieldOfView = FieldOfView;
            view.nearClipPlane = 0.05f;
            view.farClipPlane = 500f;
            view.cullingMask = LayerMask.GetMask("World", "Hazard");
            view.allowHDR = false;
            view.allowMSAA = false;

            BowViewRig bow = rig.AddComponent<BowViewRig>();
            SerializedObject serialized = new SerializedObject(bow);
            serialized.FindProperty("viewCamera").objectReferenceValue = view;
            serialized.FindProperty("worldMask.m_Bits").intValue = LayerMask.GetMask("World", "Hazard");
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Capa del casco: el sónar la ignora y ninguna otra cámara la dibuja.
            int hullLayer = LayerMask.NameToLayer("HullProxy");
            if (hullLayer >= 0)
            {
                foreach (Transform child in rig.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = hullLayer;
            }
        }

        // ------------------------------------------------- validación en Play

        private static BowViewRig _rig;
        private static LeversStation _levers;
        private static WheelStation _wheel;
        private static CrewController _crew;
        private static int _checks;
        private static int _failures;
        private static int _phase;
        private static float _startTime;
        private static float _phaseStart;
        private static bool _finished;

        /// <summary>
        /// Validación en Play de la cesión de vista: al ocupar las palancas o el
        /// timón la cámara de proa se enciende en el rect de ese jugador y al
        /// soltarlas se apaga.
        /// Entrada por lotes (sin -quit): -executeMethod SonarCrew.EditorTools.BowSetup.RunBatchPlay
        /// </summary>
        public static void RunBatchPlay()
        {
            _checks = 0;
            _failures = 0;
            _phase = 0;
            _finished = false;

            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Tick;
            _startTime = Time.realtimeSinceStartup;
            _phaseStart = _startTime;

            Debug.Log("[Proa] Validación: entrando en PLAY.");
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode || !_finished) return;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.update -= Tick;

            Debug.Log("[Proa] Validación terminada: " + (_checks - _failures) + "/" + _checks +
                      " comprobaciones OK, " + _failures + " fallos.");
            EditorApplication.Exit(_failures > 0 ? 1 : 0);
        }

        private static void Tick()
        {
            if (_finished || !EditorApplication.isPlaying || EditorApplication.isPaused) return;

            switch (_phase)
            {
                case 0:
                    if (!TryBind())
                    {
                        if (Time.realtimeSinceStartup - _startTime > MapTimeout)
                        {
                            Fail("la cámara de proa, las estaciones o la tripulación no aparecieron en " +
                                 MapTimeout + " s");
                            Finish();
                        }
                        return;
                    }

                    _phase = 1;
                    _phaseStart = Time.time;
                    return;

                case 1:
                    if (Time.time - _phaseStart < 1f) return;
                    Check(!_rig.CameraEnabled, "la vista arranca apagada");
                    CheckCession(_levers, "las palancas");
                    _phase = 2;
                    _phaseStart = Time.time;
                    return;

                case 2:
                    if (Time.time - _phaseStart < 0.2f) return;
                    CheckCession(_wheel, "el timón");
                    Finish();
                    return;
            }
        }

        private static bool TryBind()
        {
            if (_rig == null && !ServiceLocator.TryGet(out _rig)) return false;

            if (_levers == null)
            {
                LeversStation[] levers = Object.FindObjectsByType<LeversStation>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (levers.Length > 0) _levers = levers[0];
            }

            if (_wheel == null)
            {
                WheelStation[] wheels = Object.FindObjectsByType<WheelStation>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (wheels.Length > 0) _wheel = wheels[0];
            }

            if (_crew == null)
            {
                CrewController[] crews = Object.FindObjectsByType<CrewController>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (crews.Length > 0) _crew = crews[0];
            }

            return _rig != null && _rig.ViewCamera != null && _levers != null && _wheel != null && _crew != null;
        }

        /// <summary>Ocupa la estación, comprueba la vista y la suelta.</summary>
        private static void CheckCession(StationBase station, string label)
        {
            Camera crewCamera = _crew.CrewCamera;
            if (crewCamera == null)
            {
                Fail("el tripulante de prueba no tiene cámara; no se puede comprobar " + label);
                return;
            }

            if (!station.TryOccupy(_crew))
            {
                Fail("no se pudo ocupar la estación de " + label);
                return;
            }

            Check(_rig.CameraEnabled, "al ocupar " + label + " se enciende la cámara de proa");
            Check(Mathf.Approximately(_rig.ViewCamera.rect.x, crewCamera.rect.x) &&
                  Mathf.Approximately(_rig.ViewCamera.rect.width, crewCamera.rect.width),
                "la cámara de proa se dibuja en el rect del ocupante de " + label);
            Check(_rig.ViewCamera.depth > crewCamera.depth,
                "la cámara de proa se dibuja por encima de la del tripulante");

            station.Release(_crew);
            Check(!_rig.CameraEnabled, "al soltar " + label + " la cámara de proa se apaga");
        }

        private static void Finish()
        {
            _finished = true;
            EditorApplication.isPlaying = false;
        }

        private static void Check(bool condition, string description)
        {
            _checks++;
            if (condition)
            {
                Debug.Log("[Proa][OK] " + description);
                return;
            }

            Fail(description);
        }

        private static void Fail(string description)
        {
            _failures++;
            Debug.LogError("[Proa][FALLO] " + description);
        }
    }
}
