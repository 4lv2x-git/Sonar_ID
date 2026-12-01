using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Environment;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Tesoro único de la partida (hito 4). El objetivo es la pieza que el mapa
    /// ya dibuja en `TreasureSpot` —la perla del pedestal, `Perla_Tesoro`—, no el
    /// cofre dorado de pruebas que se creó mientras no había mapa. Esta
    /// herramienta le pone <see cref="TreasureCollectible"/> si falta, la deja en
    /// capa `World` y retira el placeholder antiguo (objeto, prefab y material)
    /// para que en la partida haya exactamente un tesoro: el del mapa.
    /// Es idempotente: reejecutarla no duplica nada.
    /// Menú: SonarCrew > Tesoro > Montar en el mapa.
    /// Entrada por lotes: -executeMethod SonarCrew.EditorTools.TreasureSetup.Setup
    /// </summary>
    public static class TreasureSetup
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string MapScenePath = "Assets/Scenes/OceanMap.unity";
        private const string MapSceneName = "OceanMap";

        private const string WorldRootName = "WorldRoot";
        private const string MapRootName = "MapRoot";
        private const string SubmarineName = "Submarine";
        private const string TreasureName = "Perla_Tesoro";
        private const string TreasureDisplayName = "Perla del tesoro";
        private const string PlaceholderName = "Tesoro";

        private const string LegacyPrefabPath = "Assets/Prefabs/Treasure.prefab";
        private const string LegacyMaterialPath = "Assets/Materials/World/Treasure.mat";

        /// <summary>Margen para reconocer la perla por su cota si le cambian el nombre.</summary>
        private const float SpotTolerance = 3f;

        private const float MapTimeout = 120f;
        private const float HookStep = 0.25f;

        [MenuItem("SonarCrew/Tesoro/Montar en el mapa", false, 44)]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Tesoro] Sal del modo Play antes de montar el tesoro.");
                return;
            }

            // Primero fuera el cofre de pruebas: su prefab se borra al final, y
            // hacerlo antes dejaría en la escena una instancia huérfana.
            Scene bootstrap = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            RemovePlaceholderFromBootstrap(bootstrap);
            EditorSceneManager.MarkSceneDirty(bootstrap);
            EditorSceneManager.SaveScene(bootstrap);

            Scene map = EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);
            Transform mapRoot = FindRoot(map, MapRootName);
            if (mapRoot == null)
            {
                Debug.LogError("[Tesoro] La escena del mapa no tiene una raíz '" + MapRootName + "'. Abortado.");
                return;
            }

            Transform treasure = FindTreasure(mapRoot);
            if (treasure == null)
            {
                Debug.LogError("[Tesoro] No se encuentra el tesoro del mapa ('" + TreasureName + "' o la pieza " +
                               "más cercana a TreasureSpot). Abortado.");
                return;
            }

            int worldLayer = LayerMask.NameToLayer("World");
            if (worldLayer >= 0)
            {
                foreach (Transform child in treasure.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = worldLayer;
            }

            Collider collider = treasure.GetComponent<Collider>();
            if (collider != null)
            {
                Object.DestroyImmediate(collider);
                Debug.Log("[Tesoro] Retirado el collider de la perla: el obstáculo es el pedestal, no el premio.");
            }

            TreasureCollectible collectible = treasure.GetComponent<TreasureCollectible>();
            if (collectible == null)
            {
                collectible = treasure.gameObject.AddComponent<TreasureCollectible>();
                SerializedObject serialized = new SerializedObject(collectible);
                serialized.FindProperty("displayName").stringValue = TreasureDisplayName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(map);
            }

            EditorSceneManager.MarkSceneDirty(map);
            EditorSceneManager.SaveScene(map);
            Debug.Log("[Tesoro] '" + treasure.name + "' en " + treasure.localPosition +
                      " es el único tesoro: lleva TreasureCollectible, capa World y el gancho lo captura " +
                      "a " + TreasureDisplayName + ".");

            RemoveLegacyPlaceholderAssets();
            AssetDatabase.SaveAssets();

            Debug.Log("[Tesoro] Lista la victoria con el tesoro del mapa: desciende con el casco hasta la fosa " +
                      "del pedestal y suelta cable con el gancho.");
        }

        /// <summary>
        /// Comprueba el montaje en las dos escenas: un solo tesoro, es la perla del
        /// mapa, cuelga de `MapRoot` y el gancho está en el casco.
        /// Menú: SonarCrew > Tesoro > Validar montaje.
        /// </summary>
        [MenuItem("SonarCrew/Tesoro/Validar montaje", false, 45)]
        public static void Validate()
        {
            Checker result = RunChecks();
            Debug.Log("[Tesoro] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
                      " comprobaciones OK, " + result.Failures + " fallos.");
        }

        /// <summary>Validación para lote: sale con código 1 si algo falla.</summary>
        public static void RunBatchValidate()
        {
            Checker result = RunChecks();
            Debug.Log("[Tesoro] Validación: " + (result.Checks - result.Failures) + "/" + result.Checks +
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
                    Debug.Log("[Tesoro][OK] " + description);
                    return;
                }

                Failures++;
                Debug.LogError("[Tesoro][FALLO] " + description);
            }
        }

        private static Checker RunChecks()
        {
            Checker check = new Checker();

            Scene map = EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);
            Transform mapRoot = FindRoot(map, MapRootName);
            check.Check(mapRoot != null, "el mapa tiene una raíz '" + MapRootName + "'");
            if (mapRoot == null) return check;

            Transform treasure = FindTreasure(mapRoot);
            check.Check(treasure != null, "el tesoro del mapa existe ('" + TreasureName + "')");
            if (treasure == null) return check;

            check.Check(treasure.parent == mapRoot, "el tesoro cuelga de MapRoot (contenido del mapa)");
            check.Check(Vector3.Distance(treasure.localPosition, OceanMapSetup.TreasureSpot) <= SpotTolerance,
                "el tesoro está en TreasureSpot (" + treasure.localPosition + ")");

            TreasureCollectible collectible = treasure.GetComponent<TreasureCollectible>();
            check.Check(collectible != null, "el tesoro del mapa tiene TreasureCollectible");
            if (collectible != null)
                check.Check(!string.IsNullOrEmpty(collectible.DisplayName),
                    "el tesoro se anuncia como '" + collectible.DisplayName + "'");

            TreasureCollectible[] all = Object.FindObjectsByType<TreasureCollectible>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            check.Check(all.Length == 1, "hay exactamente un tesoro en el mapa (" + all.Length + ")");

            check.Check(treasure.GetComponent<Collider>() == null,
                "el tesoro no tiene collider: el casco choca con el pedestal, no con el premio");
            check.Check(treasure.gameObject.layer == LayerMask.NameToLayer("World"),
                "el tesoro está en capa World (lo ven el sónar y la cámara del gancho)");

            Scene bootstrap = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject worldRoot = GameObject.Find(WorldRootName);
            check.Check(worldRoot != null, "Bootstrap tiene '" + WorldRootName + "'");

            bool placeholderLeft = false;
            if (worldRoot != null)
            {
                foreach (Transform child in worldRoot.transform)
                {
                    if (!IsPlaceholder(child)) continue;
                    placeholderLeft = true;
                    break;
                }
            }
            check.Check(!placeholderLeft,
                "no queda el cofre placeholder en '" + WorldRootName + "' (ni instancias huérfanas)");

            TreasureCollectible[] inBootstrap = Object.FindObjectsByType<TreasureCollectible>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            check.Check(inBootstrap.Length == 0,
                "Bootstrap no lleva tesoro propio: el objetivo es contenido del mapa (" + inBootstrap.Length + ")");

            GameObject submarine = GameObject.Find(SubmarineName);
            check.Check(submarine != null, "Bootstrap tiene el casco '" + SubmarineName + "'");
            if (submarine != null)
            {
                GrappleHook hook = submarine.GetComponentInChildren<GrappleHook>(true);
                check.Check(hook != null, "el gancho cuelga del casco");
                check.Check(hook == null || hook.MaxDepth > 1f,
                    "el gancho tiene cable suficiente (" + (hook == null ? 0f : hook.MaxDepth) + " m)");
            }

            check.Check(AssetDatabase.LoadAssetAtPath<GameObject>(LegacyPrefabPath) == null,
                "el prefab del placeholder ya no existe");
            check.Check(AssetDatabase.LoadAssetAtPath<Material>(LegacyMaterialPath) == null,
                "el material del placeholder ya no existe");
            check.Check(IsInBuildSettings(MapScenePath), "'" + MapSceneName + "' sigue en Build Settings");

            return check;
        }

        private static bool IsInBuildSettings(string scenePath)
        {
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.path == scenePath && scene.enabled) return true;
            }
            return false;
        }

        // ------------------------------------------------------------- helpers

        /// <summary>Busca la perla por nombre y, si la renombraron, por cercanía al spot.</summary>
        private static Transform FindTreasure(Transform mapRoot)
        {
            Transform byName = FindDeep(mapRoot, TreasureName);
            if (byName != null) return byName;

            Transform best = null;
            float bestDistance = SpotTolerance;
            foreach (MeshRenderer renderer in mapRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                float distance = Vector3.Distance(renderer.transform.localPosition, OceanMapSetup.TreasureSpot);
                if (distance > bestDistance) continue;
                bestDistance = distance;
                best = renderer.transform;
            }

            return best;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindRoot(Scene scene, string name)
        {
            if (!scene.IsValid()) return null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == name) return root.transform;
            return null;
        }

        /// <summary>Retira el cofre de pruebas del `WorldRoot`. Devuelve true si quitó algo.</summary>
        private static bool RemovePlaceholderFromBootstrap(Scene bootstrap)
        {
            bool removed = false;
            GameObject worldRoot = GameObject.Find(WorldRootName);
            if (worldRoot != null)
            {
                Transform root = worldRoot.transform;
                for (int i = root.childCount - 1; i >= 0; i--)
                {
                    Transform child = root.GetChild(i);
                    if (!IsPlaceholder(child)) continue;

                    Debug.Log("[Tesoro] Retirado el cofre placeholder '" + child.name + "' de Bootstrap.");
                    Object.DestroyImmediate(child.gameObject);
                    removed = true;
                }
            }

            // Por si quedara una instancia fuera del WorldRoot con otro nombre.
            foreach (TreasureCollectible stray in Object.FindObjectsByType<TreasureCollectible>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (stray == null || stray.gameObject.scene != bootstrap) continue;
                Object.DestroyImmediate(stray.gameObject);
                removed = true;
                Debug.Log("[Tesoro] Retirado un tesoro suelto de Bootstrap ('" + stray.name + "').");
            }

            return removed;
        }

        /// <summary>
        /// Reconoce el cofre de pruebas: por nombre, por llevar el componente del
        /// tesoro o por ser una instancia huérfana de un prefab ya borrado (su
        /// nombre pasa a "Tesoro (Missing Prefab with guid: …)").
        /// </summary>
        private static bool IsPlaceholder(Transform child)
        {
            if (child.name.StartsWith(PlaceholderName)) return true;
            if (child.GetComponentInChildren<TreasureCollectible>(true) != null) return true;
            return PrefabUtility.GetPrefabInstanceStatus(child.gameObject) == PrefabInstanceStatus.MissingAsset;
        }

        private static void RemoveLegacyPlaceholderAssets()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(LegacyPrefabPath) != null)
            {
                AssetDatabase.DeleteAsset(LegacyPrefabPath);
                Debug.Log("[Tesoro] Borrado el prefab del placeholder: " + LegacyPrefabPath);
            }

            if (AssetDatabase.LoadAssetAtPath<Material>(LegacyMaterialPath) != null)
            {
                AssetDatabase.DeleteAsset(LegacyMaterialPath);
                Debug.Log("[Tesoro] Borrado el material del placeholder: " + LegacyMaterialPath);
            }
        }

        // ------------------------------------------------- validación en Play

        private static GameFlow _flow;
        private static GrappleHook _hook;
        private static TreasureCollectible _treasure;
        private static SubmarineProxy _proxy;
        private static IntegrityState _integrity;
        private static int _checks;
        private static int _failures;
        private static int _phase;
        private static float _startTime;
        private static float _phaseStart;
        private static float _lastBindLog;
        private static bool _finished;

        /// <summary>
        /// Validación en Play del hito 4 con el tesoro del mapa: coloca el casco
        /// sobre la fosa del pedestal, suelta cable y comprueba que la perla se
        /// recupera y que eso pasa la partida a victoria, igual que con el cofre
        /// de pruebas.
        /// Entrada por lotes (sin -quit): -executeMethod SonarCrew.EditorTools.TreasureSetup.RunBatchPlay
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
            _lastBindLog = _startTime;

            Debug.Log("[Tesoro] Validación: entrando en PLAY.");
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode || !_finished) return;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.update -= Tick;

            Debug.Log("[Tesoro] Validación terminada: " + (_checks - _failures) + "/" + _checks +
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
                        if (Time.realtimeSinceStartup - _lastBindLog > 5f)
                        {
                            _lastBindLog = Time.realtimeSinceStartup;
                            Debug.Log("[Tesoro] Esperando para la prueba: " + _bindReport);
                        }

                        if (Time.realtimeSinceStartup - _startTime > MapTimeout)
                        {
                            Fail("el casco, el gancho o el tesoro del mapa no aparecieron en " +
                                 MapTimeout + " s (" + _bindReport + ")");
                            Finish();
                        }
                        return;
                    }

                    _phase = 1;
                    _phaseStart = Time.time;
                    return;

                case 1:
                    CheckBindings();
                    TeleportHullOverTreasure();
                    _phase = 2;
                    _phaseStart = Time.time;
                    return;

                case 2:
                    if (Time.time - _phaseStart < 1f) return;

                    Check(_flow.State == GameState.Playing,
                        "el casco llega a la fosa del tesoro con la partida en juego");
                    Check(_integrity == null || _integrity.SevereRoomCount == 0,
                        "la maniobra de la prueba no deja salas dañadas");
                    _phase = 3;
                    _phaseStart = Time.time;
                    return;

                case 3:
                    if (Time.time - _phaseStart > 10f)
                    {
                        Fail("la punta del gancho no capturó el tesoro en 10 s");
                        Finish();
                        return;
                    }

                    if (_treasure.IsRecovered)
                    {
                        _phase = 4;
                        _phaseStart = Time.time;
                        return;
                    }

                    if (_hook.Depth >= _hook.MaxDepth - 0.001f)
                    {
                        Fail("el gancho agotó su cable (" + _hook.MaxDepth.ToString("0.0") +
                             " m) sin tocar el tesoro del mapa");
                        Finish();
                        return;
                    }

                    _hook.SetDepth(_hook.Depth + HookStep);
                    return;

                case 4:
                    if (Time.time - _phaseStart < 0.2f) return;

                    Check(_treasure.IsRecovered, "el gancho recupera el tesoro del mapa");
                    Check(_treasure.transform.IsChildOf(_hook.transform),
                        "el tesoro sube colgado del gancho");
                    Check(_flow.State == GameState.Victory,
                        "recuperar el tesoro del mapa pasa la partida a victoria");
                    Finish();
                    return;
            }
        }

        private static string _bindReport = "";

        private static bool TryBind()
        {
            if (_flow == null) ServiceLocator.TryGet(out _flow);
            if (_hook == null) ServiceLocator.TryGet(out _hook);
            if (_treasure == null) ServiceLocator.TryGet(out _treasure);
            if (_proxy == null) ServiceLocator.TryGet(out _proxy);
            if (_integrity == null) ServiceLocator.TryGet(out _integrity);

            string missing = "";
            if (_flow == null) missing += "GameFlow ";
            if (_hook == null) missing += "GrappleHook ";
            if (_treasure == null) missing += "tesoro ";
            if (_proxy == null) missing += "proxy ";
            if (_flow != null && _flow.State != GameState.Playing)
                missing += "(estado " + _flow.State + ") ";
            if (!SceneManager.GetSceneByName(MapSceneName).isLoaded)
                missing += "(mapa sin cargar) ";
            if (_treasure != null && !IsMapTreasure(_treasure))
                missing += "(el tesoro no cuelga del MapRoot) ";
            if (_proxy != null && _proxy.Body == null) missing += "(proxy sin Rigidbody) ";

            _bindReport = missing.Length == 0 ? "listo" : missing;
            return missing.Length == 0;
        }

        /// <summary>
        /// El tesoro es contenido del mapa: cuelga de `MapRoot`. En partida no se
        /// comprueba por escena porque `MapRootAttachment` parenta el mapa bajo el
        /// `WorldRoot` de Bootstrap y Unity se lleva la jerarquía entera a esa
        /// escena.
        /// </summary>
        private static bool IsMapTreasure(TreasureCollectible treasure)
        {
            GameObject mapRoot = GameObject.Find(MapRootName);
            return mapRoot != null && treasure.transform.IsChildOf(mapRoot.transform);
        }

        private static void CheckBindings()
        {
            Check(IsMapTreasure(_treasure),
                "el único tesoro es contenido del mapa: cuelga del MapRoot de '" + MapSceneName + "'");
            Check(_treasure.TryGetComponent<TreasureCollectible>(out _),
                "el tesoro del mapa lleva TreasureCollectible");

            TreasureCollectible[] all = Object.FindObjectsByType<TreasureCollectible>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            Check(all.Length == 1, "en partida hay exactamente un tesoro (" + all.Length + ")");

            GameObject worldRoot = GameObject.Find(WorldRootName);
            Check(worldRoot == null || worldRoot.transform.Find(PlaceholderName) == null,
                "no queda el cofre placeholder en partida");

            Check(_hook.transform.IsChildOf(_proxy.transform), "el gancho cuelga del casco y navega con él");
        }

        /// <summary>
        /// Lleva el casco sobre la perla sin cruzar el mapa a motor: es la
        /// maniobra que haría el jugador al llegar a la fosa, y deja el cable a
        /// tiro de la punta.
        /// </summary>
        private static void TeleportHullOverTreasure()
        {
            Rigidbody body = _proxy.Body;
            Vector3 target = _treasure.transform.position + Vector3.up * 4.5f;
            body.position = target;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();

            float toSurface = _treasure.DistanceTo(body.position - Vector3.up * 1.05f);
            Debug.Log("[Tesoro] Casco colocado en " + target + "; la punta del gancho arranca a " +
                      toSurface.ToString("0.00") + " m del tesoro (captura a " + CaptureRadius(_hook) + " m).");
        }

        private static float CaptureRadius(GrappleHook hook)
        {
            SerializedObject serialized = new SerializedObject(hook);
            SerializedProperty radius = serialized.FindProperty("captureRadius");
            return radius != null ? radius.floatValue : 0f;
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
                Debug.Log("[Tesoro][OK] " + description);
                return;
            }

            Fail(description);
        }

        private static void Fail(string description)
        {
            _failures++;
            Debug.LogError("[Tesoro][FALLO] " + description);
        }
    }
}
