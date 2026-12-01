using System.IO;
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
    /// Validación del mapa del interior en PLAY (persona A): abre Bootstrap, el
    /// GameFlow carga el interior aditivo, activa el tripulante del slot 0 (sin
    /// gamepad, en lote no hay) y lo pasea con su CharacterController por todas
    /// las salas: cruza las cuatro puertas de mamparo y para junto a las nueve
    /// estaciones, midiendo que ninguna estación queda fuera del radio de
    /// interacción y que el recorrido no se atasca. Comprueba además que los
    /// cuatro puntos de aparición están libres.
    ///
    /// Comprueba también el montaje: 5 salas HullRoom, 9 estaciones, el pozo del
    /// gancho en el origen del marco estático y el aparejo del hito 4, y captura
    /// dos vistas integradas con la iluminación real de la partida.
    ///
    /// Entrada por lotes (SIN -quit: el ciclo de play lo cierra todo):
    /// -executeMethod SonarCrew.EditorTools.InteriorMapPlayValidation.RunBatchPlay
    /// </summary>
    public static class InteriorMapPlayValidation
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string InteriorSceneName = "SubmarineInterior";
        private const string OutputFolder = "Captures/interior_play";
        private const int Width = 1280;
        private const int Height = 720;

        /// <summary>Velocidad del paseo, la misma que CrewController (3,5 m/s).</summary>
        private const float WalkSpeed = 3.5f;

        /// <summary>Un waypoint bloqueado este tiempo (en total) aborta con error.</summary>
        private const float StallAbortSeconds = 2.5f;

        /// <summary>Margen tras cargar el interior antes de empezar a caminar.</summary>
        private const float SettleSeconds = 2f;

        private struct Waypoint
        {
            public Vector3 Position;
            /// <summary>Estación que debe quedar al alcance al llegar (nombre de prefab).</summary>
            public string Station;

            public Waypoint(Vector3 position, string station = null)
            {
                Position = position;
                Station = station;
            }
        }

        /// <summary>
        /// Recorrido de aparición a popa: cruza las cuatro puertas de mamparo
        /// (z = +8, +16, -8, -16) siempre de frente por el eje y para al alcance
        /// de cada una de las nueve estaciones. Las mesas del sónar y del mapa
        /// y la base del periscopio quedan sobre el eje, así que el rodeo va por
        /// estribor. El radio de interacción del CrewController es 2,2 m.
        /// </summary>
        private static readonly Waypoint[] Path =
        {
            new Waypoint(new Vector3(-2f, 1f, -2f)),                                 // aparición (slot 0)
            new Waypoint(new Vector3(-0.4f, 1f, 4.2f), "Station_Engine"),            // motor (la turbina sobresale al pasillo)
            new Waypoint(new Vector3(1.8f, 1f, 5f), "Station_Power"),               // cuadro eléctrico
            new Waypoint(new Vector3(0f, 1f, 1.5f)),                                 // pre-puerta norte
            new Waypoint(new Vector3(0f, 1f, 8.6f)),                                 // puerta sensores|máquinas
            new Waypoint(new Vector3(0f, 1f, 11.6f), "Station_Sonar"),               // sónar
            new Waypoint(new Vector3(2.2f, 1f, 11.6f)),                              // rodeo este de la mesa
            new Waypoint(new Vector3(2.2f, 1f, 14.8f)),
            new Waypoint(new Vector3(0f, 1f, 14.8f)),
            new Waypoint(new Vector3(0f, 1f, 16.4f)),                                // puerta mandos|sensores
            new Waypoint(new Vector3(0f, 1f, 17f), "Station_Periscope"),            // periscopio
            new Waypoint(new Vector3(-1.5f, 1f, 17.6f)),                             // rodeo de la base
            new Waypoint(new Vector3(-1.5f, 1f, 19.9f), "Station_Wheel"),           // timón
            new Waypoint(new Vector3(1.5f, 1f, 19.9f), "Station_Levers"),           // palancas
            new Waypoint(new Vector3(1.5f, 1f, 17.6f)),                              // regreso
            new Waypoint(new Vector3(0f, 1f, 16.4f)),                                // puerta, de frente
            new Waypoint(new Vector3(2.2f, 1f, 14.8f)),                             // regreso por el este
            new Waypoint(new Vector3(2.2f, 1f, 11.6f)),
            new Waypoint(new Vector3(0f, 1f, 8.6f)),                                 // puerta, de frente
            new Waypoint(new Vector3(0f, 1f, 0f)),                                   // pozo del gancho
            new Waypoint(new Vector3(0f, 1f, -8.6f)),                                // puerta máquinas|información
            new Waypoint(new Vector3(2.2f, 1f, -9.5f)),                             // rodeo este de la mesa
            new Waypoint(new Vector3(1.6f, 1f, -11.5f), "Station_Map"),             // mapa
            new Waypoint(new Vector3(1.8f, 1f, -13.4f)),
            new Waypoint(new Vector3(-2.5f, 1f, -14f), "Station_Sensors"),         // sensores
            new Waypoint(new Vector3(0f, 1f, -14.8f)),
            new Waypoint(new Vector3(0f, 1f, -16.4f)),                               // puerta información|gancho
            new Waypoint(new Vector3(0f, 1f, -20f), "Station_Grapple")               // cabestrante: parada frente a la consola
        };

        private static float _playStartTime;
        private static float _readyTime = -1f;
        private static float _stallSeconds;
        private static int _waypoint;
        private static bool _finishing;
        private static bool _walkDone;
        private static CharacterController _walker;
        private static int _errors;

        public static void RunBatchPlay()
        {
            Directory.CreateDirectory(OutputFolder);
            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            _playStartTime = Time.realtimeSinceStartup;
            _readyTime = -1f;
            _stallSeconds = 0f;
            _waypoint = 0;
            _finishing = false;
            _walkDone = false;
            _walker = null;
            _errors = 0;

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += WalkUpdate;
            EditorApplication.isPlaying = true;
            Debug.Log("[Mapa interior] Entrando en PLAY para validar el recorrido del interior.");
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode && _finishing)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.update -= WalkUpdate;

                if (_errors > 0)
                    Debug.LogError("[Mapa interior] Validación terminada con " + _errors + " errores.");
                else
                    Debug.Log("[Mapa interior] Validación del recorrido en verde: " + Path.Length +
                              " waypoints, 4 puertas cruzadas y 9 estaciones al alcance.");

                EditorApplication.Exit(_errors > 0 ? 1 : 0);
            }
        }

        private static void WalkUpdate()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
            if (_finishing) return;

            Scene interior = SceneManager.GetSceneByName(InteriorSceneName);
            float elapsed = Time.realtimeSinceStartup - _playStartTime;
            if (!interior.isLoaded)
            {
                if (elapsed > 90f)
                {
                    Fail("el interior aditivo no cargó en 90 s.");
                    Finish();
                }
                return;
            }

            if (_readyTime < 0f)
            {
                _readyTime = Time.realtimeSinceStartup;
                if (!ValidateAssembly())
                {
                    Finish();
                    return;
                }
                return;
            }

            if (Time.realtimeSinceStartup - _readyTime < SettleSeconds) return;

            if (!_walkDone)
            {
                WalkStep();
                return;
            }

            if (!CaptureDone())
            {
                Fail("no se pudieron escribir las capturas de play en " + OutputFolder + ".");
            }
            Finish();
        }

        /// <summary>Comprobaciones de montaje antes de caminar.</summary>
        private static bool ValidateAssembly()
        {
            bool ok = true;

            HullRoom[] rooms = Object.FindObjectsByType<HullRoom>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (rooms.Length != 5)
            {
                Fail("hay " + rooms.Length + " salas HullRoom, se esperaban 5.");
                ok = false;
            }

            StationBase[] stations = Object.FindObjectsByType<StationBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (stations.Length != 9)
            {
                Fail("hay " + stations.Length + " estaciones, se esperaban 9.");
                ok = false;
            }

            if (Object.FindObjectsByType<GrappleHook>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length == 0)
            {
                Fail("no hay aparejo GrappleHook en el interior.");
                ok = false;
            }

            GameObject well = GameObject.Find("PozoGancho");
            if (well == null)
            {
                Fail("no se encuentra el pozo del gancho (PozoGancho).");
                ok = false;
            }
            else if (well.transform.position.sqrMagnitude > 0.01f)
            {
                Fail("el pozo del gancho no está en el origen del marco estático: " + well.transform.position);
                ok = false;
            }

            if (!CheckSpawnsAreClear()) ok = false;

            PlayerSlot slot = FindSlot("PlayerSlot_0");
            if (slot == null)
            {
                Fail("no se encuentra PlayerSlot_0.");
                return false;
            }

            slot.SetActive(true);
            _walker = slot.GetComponent<CharacterController>();
            if (_walker == null)
            {
                Fail("PlayerSlot_0 no tiene CharacterController.");
                return false;
            }

            return ok;
        }

        /// <summary>Los cuatro puntos de aparición deben estar libres de colliders del casco.</summary>
        private static bool CheckSpawnsAreClear()
        {
            bool ok = true;
            for (int i = 0; i < 4; i++)
            {
                PlayerSlot slot = FindSlot("PlayerSlot_" + i);
                if (slot == null)
                {
                    Fail("no se encuentra PlayerSlot_" + i + ".");
                    ok = false;
                    continue;
                }

                Vector3 center = slot.transform.position;
                Collider[] hits = Physics.OverlapBox(center, new Vector3(0.4f, 0.9f, 0.4f),
                    Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                foreach (Collider hit in hits)
                {
                    if (hit == null) continue;
                    if (hit.GetComponentInParent<CharacterController>() != null) continue;
                    Fail("el punto de aparición PlayerSlot_" + i + " choca con " + hit.name + " (" + hit.GetType().Name + ").");
                    ok = false;
                }
            }
            return ok;
        }

        private static void WalkStep()
        {
            if (_waypoint >= Path.Length)
            {
                _walkDone = true;
                Debug.Log("[Mapa interior] Recorrido completo: " + Path.Length + " waypoints sin atascos.");
                return;
            }

            Waypoint waypoint = Path[_waypoint];
            Vector3 position = _walker.transform.position;
            Vector2 toTarget = new Vector2(waypoint.Position.x - position.x, waypoint.Position.z - position.z);
            float distance = toTarget.magnitude;

            if (distance < 0.15f)
            {
                AssertStationInRange(waypoint);
                Debug.Log("[Mapa interior] Waypoint " + _waypoint + " en " +
                          _walker.transform.position.ToString("F2") + ".");
                _waypoint++;
                _stallSeconds = 0f;
                return;
            }

            Vector2 direction = toTarget / distance;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 motion = new Vector3(direction.x * WalkSpeed * dt, 0f, direction.y * WalkSpeed * dt);
            _walker.Move(motion);

            float moved = Vector2.Distance(
                new Vector2(position.x, position.z),
                new Vector2(_walker.transform.position.x, _walker.transform.position.z));

            // Atasco: se esperaba avanzar y apenas se movió.
            if (moved < motion.magnitude * 0.3f)
                _stallSeconds += dt;
            else
                _stallSeconds = Mathf.Max(0f, _stallSeconds - dt * 0.5f);

            if (_stallSeconds > StallAbortSeconds)
            {
                // Volcado diagnóstico: qué colliders rodean el punto de atasco.
                Vector3 stuck = _walker.transform.position;
                Collider[] around = Physics.OverlapSphere(stuck + Vector3.up * 0.5f, 1.2f, ~0, QueryTriggerInteraction.Ignore);
                System.Text.StringBuilder blockers = new System.Text.StringBuilder();
                foreach (Collider collider in around)
                {
                    if (blockers.Length > 300) break;
                    blockers.Append(collider.name)
                        .Append('(').Append(collider.transform.position.ToString("F1")).Append(") ");
                }
                Fail("atascado rumbo al waypoint " + _waypoint + " (" + waypoint.Position +
                     ", estación '" + waypoint.Station + "') desde " +
                     _walker.transform.position.ToString("F2") + ": el interior bloquea el paso. Alrededor (1,2 m): " +
                     around.Length + " colliders: " + blockers);
                _walkDone = true;
            }
        }

        /// <summary>La parada debe dejar la estación dentro del radio de interacción (2,2 m).</summary>
        private static void AssertStationInRange(Waypoint waypoint)
        {
            if (waypoint.Station == null) return;

            GameObject station = GameObject.Find("Estacion_" + waypoint.Station.Replace("Station_", ""));
            if (station == null)
            {
                Fail("no se encuentra la estación instanciada de " + waypoint.Station + ".");
                return;
            }

            float distance = Vector3.Distance(waypoint.Position, station.transform.position);
            if (distance > 2.2f)
            {
                Fail("la parada de " + waypoint.Station + " queda a " + distance.ToString("0.00") +
                     " m de la estación; el radio de interacción es 2,2 m.");
                return;
            }

            Debug.Log("[Mapa interior] " + waypoint.Station + " al alcance: " + distance.ToString("0.0") + " m.");
        }

        private static bool CaptureDone()
        {
            int shots = 0;
            shots += CapturePlay(new Vector3(1.5f, 1.6f, 17.6f), new Vector3(0f, 1.3f, 21.6f), 78f, "play_vista_mandos");
            shots += CapturePlay(new Vector3(0.8f, 1.6f, 5.8f), new Vector3(-0.8f, 0.9f, -2.5f), 80f, "play_vista_maquinas");
            return shots == 2;
        }

        private static int CapturePlay(Vector3 position, Vector3 lookAt, float fov, string name)
        {
            GameObject cameraObject = new GameObject("PlayCam_" + name);
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.position = position;
            cameraObject.transform.LookAt(lookAt);
            camera.fieldOfView = fov;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 300f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.01f, 0.02f, 0.04f, 1f);

            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            camera.targetTexture = rt;
            camera.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            string path = OutputFolder + "/" + name + ".png";
            File.WriteAllBytes(path, shot.EncodeToPNG());

            camera.targetTexture = null;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(cameraObject);
            return File.Exists(path) ? 1 : 0;
        }

        private static PlayerSlot FindSlot(string name)
        {
            foreach (PlayerSlot slot in Object.FindObjectsByType<PlayerSlot>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (slot.gameObject.name == name) return slot;
            }
            return null;
        }

        private static void Fail(string reason)
        {
            Debug.LogError("[Mapa interior] VALIDACIÓN: " + reason);
            _errors++;
        }

        private static void Finish()
        {
            _finishing = true;
            EditorApplication.isPlaying = false;
        }
    }
}
