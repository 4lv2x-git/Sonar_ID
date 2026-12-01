using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Environment;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Validación integrada del mapa OceanMap (persona A): abre Bootstrap con el
    /// mapa aditivo, entra en PLAY (el interior se carga desde GameFlow), activa
    /// la cámara real del periscopio de la persona B y captura los cuatro rumbos
    /// desde la posición de aparejo. Comprueba además que el mapa queda bajo el
    /// WorldRoot al parentarse MapRootAttachment y que no hay errores en consola.
    ///
    /// Hito 6a — sondas funcionales tras las capturas: la partida es de solo
    /// lectura, así que las sondas MUEVEN los hazards hasta el casco (nada se
    /// guarda): una corriente lateral y la vertical se recolocan sobre el proxy
    /// para medir si lo empujan, y una mina se planta bajo el casco para verificar
    /// que detona (impulso al proxy y se desactiva).
    ///
    /// Entrada por lotes (SIN -quit: el ciclo de play lo cierra todo):
    /// -executeMethod SonarCrew.EditorTools.OceanMapPlayValidation.RunBatchPlay
    /// </summary>
    public static class OceanMapPlayValidation
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string MapPath = "Assets/Scenes/OceanMap.unity";
        private const string InteriorSceneName = "SubmarineInterior";
        private const string OutputFolder = "Captures/oceanmap_play";
        private const int Width = 1280;
        private const int Height = 720;

        private static readonly float[] CaptureYaws = { 0f, 90f, 180f, 270f };
        private static readonly string[] CaptureNames =
        {
            "periscope_00_norte", "periscope_90_este",
            "periscope_180_sur", "periscope_270_oeste"
        };

        private const float CurrentProbeSeconds = 1.5f;
        private const float CurrentProbeMinSpeed = 0.25f;
        private const float MineProbeTimeout = 6f;

        private static float _playStartTime;
        private static int _captured;
        private static bool _finishing;

        // Sondas 6a: 0 = desactivado; 1 = midiendo corriente lateral;
        // 2 = asentando el teletransporte previo a la sonda vertical;
        // 3 = midiendo corriente vertical; 4 = esperando la detonación de la mina.
        private static int _probePhase;
        private static float _probeDeadline;
        private static CurrentVolume _probeCurrent;
        private static Vector3 _probeForceDirection;
        private static Mine _probeMine;
        private static Rigidbody _probeHull;
        private static int _probesOk;
        private static int _probesTotal;

        public static void RunBatchPlay()
        {
            Directory.CreateDirectory(OutputFolder);
            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Additive);

            _captured = 0;
            _finishing = false;
            _probePhase = 0;
            _probesOk = 0;
            _probesTotal = 0;
            _playStartTime = Time.realtimeSinceStartup;

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += WaitForInterior;
            EditorApplication.isPlaying = true;
            Debug.Log("OceanMapPlayValidation: entrando en PLAY para la validación del periscopio.");
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode && _finishing)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.update -= WaitForInterior;
                EditorApplication.Exit(0);
            }
        }

        private static void WaitForInterior()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
            if (_finishing) return;

            // Esperar al interior aditivo y a que MapRootAttachment se parente.
            Scene interior = SceneManager.GetSceneByName(InteriorSceneName);
            float elapsed = Time.realtimeSinceStartup - _playStartTime;
            if (!interior.isLoaded || elapsed < 6f)
            {
                if (elapsed > 90f)
                {
                    Debug.LogError("OceanMapPlayValidation: el interior no cargó en 90 s.");
                    _finishing = true;
                    EditorApplication.isPlaying = false;
                }
                return;
            }

            if (elapsed < 10f) return;   // margen para física, rebase y parentado

            if (_captured == 0)
            {
                GameObject mapRoot = GameObject.Find("MapRoot");
                if (mapRoot == null)
                {
                    Debug.LogError("OceanMapPlayValidation: MapRoot no existe en play.");
                    _finishing = true;
                    EditorApplication.isPlaying = false;
                    return;
                }
                if (mapRoot.transform.parent == null ||
                    mapRoot.transform.parent.name != "WorldRoot")
                {
                    Debug.LogError("OceanMapPlayValidation: MapRoot no quedó bajo WorldRoot en play. " +
                                   "Padre: " + (mapRoot.transform.parent != null ? mapRoot.transform.parent.name : "ninguno"));
                    _finishing = true;
                    EditorApplication.isPlaying = false;
                    return;
                }
                Debug.Log("OceanMapPlayValidation: MapRoot correctamente bajo WorldRoot en play.");
            }

            if (_probePhase > 0)
            {
                UpdateProbes();
                return;
            }

            CaptureNext();
        }

        private static void CaptureNext()
        {
            if (_captured >= CaptureYaws.Length)
            {
                StartProbes();
                return;
            }

            Transform head = FindPeriscopeHead();
            Camera periscope = FindPeriscopeCamera();
            if (head == null || periscope == null)
            {
                Debug.LogError("OceanMapPlayValidation: no se encuentra la cabeza o la cámara del periscopio " +
                               "(¿está montado Station_Periscope en el interior?).");
                _finishing = true;
                EditorApplication.isPlaying = false;
                return;
            }

            head.localRotation = Quaternion.Euler(0f, CaptureYaws[_captured], 0f);
            bool cameraWas = periscope.enabled;
            periscope.enabled = true;
            periscope.rect = new Rect(0f, 0f, 1f, 1f);

            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            periscope.targetTexture = rt;
            periscope.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            string path = OutputFolder + "/" + CaptureNames[_captured] + ".png";
            File.WriteAllBytes(path, shot.EncodeToPNG());

            periscope.targetTexture = null;
            periscope.enabled = cameraWas;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);
            _captured++;
        }

        // ------------------------------------------------ sondas (hito 6a)

        /// <summary>Localiza el rigidbody del proxy para las sondas.</summary>
        private static bool TryFindHull(out Rigidbody hull)
        {
            hull = null;
            SubmarineProxy[] proxies = Object.FindObjectsByType<SubmarineProxy>(FindObjectsInactive.Include);
            foreach (SubmarineProxy proxy in proxies)
            {
                hull = proxy.GetComponent<Rigidbody>();
                if (hull != null) return true;
            }
            return false;
        }

        private static void StartProbes()
        {
            if (!TryFindHull(out _probeHull))
            {
                Debug.LogError("OceanMapPlayValidation (6a): no se encuentra el Rigidbody del proxy; sondas canceladas.");
                FinishProbes();
                return;
            }

            CurrentVolume[] volumes = Object.FindObjectsByType<CurrentVolume>(FindObjectsInactive.Exclude);

            CurrentVolume strongest = null;
            float strongestSqr = 0f;
            foreach (CurrentVolume volume in volumes)
            {
                Vector3 force = volume.Force;
                if (force.sqrMagnitude > strongestSqr)
                {
                    strongestSqr = force.sqrMagnitude;
                    strongest = volume;
                }
            }

            if (strongest == null)
            {
                Debug.LogError("OceanMapPlayValidation (6a): no hay corrientes activas con config en el mapa.");
                BeginVerticalTeleport();
                return;
            }

            BeginCurrentProbe(strongest, "lateral");
        }

        /// <summary>
        /// Recoloca la corriente sobre el casco (la partida es de solo lectura,
        /// nada se guarda) y anula su velocidad para medir solo el empuje.
        /// Log de diagnóstico: casco, volumen y solape exacto que hará el
        /// CurrentVolume en su FixedUpdate.
        /// </summary>
        private static void BeginCurrentProbe(CurrentVolume volume, string label)
        {
            _probeCurrent = volume;
            _probeForceDirection = volume.transform.TransformDirection(volume.Force).normalized;
            volume.transform.position = _probeHull.position;
            _probeHull.linearVelocity = Vector3.zero;
            _probeHull.angularVelocity = Vector3.zero;
            _probeDeadline = Time.realtimeSinceStartup + CurrentProbeSeconds;
            _probePhase = 1;
            _probesTotal++;

            // Diagnóstico: reproducir el OverlapBox del CurrentVolume.
            BoxCollider box = volume.GetComponent<BoxCollider>();
            Collider[] overlap = new Collider[8];
            int hits = box != null
                ? Physics.OverlapBoxNonAlloc(box.transform.TransformPoint(box.center),
                    Vector3.Scale(box.size * 0.5f, box.transform.lossyScale), overlap,
                    box.transform.rotation, 1 << LayerMask.NameToLayer("HullProxy"),
                    QueryTriggerInteraction.Ignore)
                : 0;
            string overlapNames = hits > 0 ? overlap[0].name + " (capa " + overlap[0].gameObject.layer + ")" : "NINGUNO";
            Debug.Log("OceanMapPlayValidation (6a): sondendo corriente " + label + " '" +
                      volume.name + "' con fuerza " + volume.Force.ToString("F2") +
                      " sobre el casco. Casco en " + _probeHull.position.ToString("F1") +
                      ", volumen en " + volume.transform.position.ToString("F1") +
                      ", solape HullProxy: " + hits + " → " + overlapNames + ".");
        }

        private static void MeasureCurrentProbe(string label)
        {
            float along = Vector3.Dot(_probeHull.linearVelocity, _probeForceDirection);
            float speed = _probeHull.linearVelocity.magnitude;
            if (along > CurrentProbeMinSpeed)
            {
                _probesOk++;
                Debug.Log("OceanMapPlayValidation (6a): OK corriente " + label + " '" + _probeCurrent.name +
                          "': empuje al casco de " + along.ToString("F2") + " m/s en la dirección de la fuerza " +
                          "(velocidad total " + speed.ToString("F2") + " m/s).");
            }
            else
            {
                Debug.LogError("OceanMapPlayValidation (6a): FALLO corriente " + label + " '" +
                               _probeCurrent.name + "': componente del empuje " + along.ToString("F2") +
                               " m/s (mínimo " + CurrentProbeMinSpeed + " m/s). Diagnóstico: casco en " +
                               _probeHull.position.ToString("F1") + ", volumen en " +
                               _probeCurrent.transform.position.ToString("F1") + ", velocidad " +
                               _probeHull.linearVelocity.ToString("F2") + " m/s.");
            }
        }

        /// <summary>Planta la primera mina activa bajo el casco y lo deja caer sobre ella.</summary>
        private static void BeginMineProbe()
        {
            Mine[] mines = Object.FindObjectsByType<Mine>(FindObjectsInactive.Exclude);
            _probeMine = null;
            foreach (Mine mine in mines)
            {
                if (!mine.gameObject.activeInHierarchy) continue;
                if (!mine.name.StartsWith("Mina_")) continue;
                _probeMine = mine;
                break;
            }

            if (_probeMine == null)
            {
                Debug.LogError("OceanMapPlayValidation (6a): no queda ninguna mina activa que sondar.");
                FinishProbes();
                return;
            }

            // Bajo el bounds REAL del casco, a un metro de su panza: contacto
            // garantizado sin quedarse incrustada dentro del collider.
            Collider hullCollider = _probeHull.GetComponent<Collider>();
            Bounds hullBounds = hullCollider != null ? hullCollider.bounds : new Bounds(_probeHull.position, Vector3.one * 4f);
            Vector3 mineSpot = new Vector3(_probeHull.position.x, hullBounds.min.y - 1f, _probeHull.position.z);
            _probeMine.transform.position = mineSpot;
            _probeHull.linearVelocity = new Vector3(0f, -1f, 0f);
            _probeHull.angularVelocity = Vector3.zero;
            _probeDeadline = Time.realtimeSinceStartup + MineProbeTimeout;
            _probePhase = 4;
            _probesTotal++;
            Debug.Log("OceanMapPlayValidation (6a): mina '" + _probeMine.name +
                      "' recolocada bajo el casco en " + mineSpot.ToString("F1") +
                      " (bounds del casco " + hullBounds.min.ToString("F1") + "…" +
                      hullBounds.max.ToString("F1") + "), esperando detonación.");
        }

        private static void UpdateProbes()
        {
            switch (_probePhase)
            {
                case 1:
                    if (Time.realtimeSinceStartup < _probeDeadline) return;
                    MeasureCurrentProbe("lateral");
                    BeginVerticalTeleport();
                    return;

                case 2:
                    if (Time.realtimeSinceStartup < _probeDeadline) return;
                    BeginVerticalMeasure();
                    return;

                case 3:
                    if (Time.realtimeSinceStartup < _probeDeadline) return;
                    MeasureCurrentProbe("vertical");
                    BeginMineProbe();
                    return;

                case 4:
                    if (!_probeMine.gameObject.activeSelf)
                    {
                        _probesOk++;
                        Debug.Log("OceanMapPlayValidation (6a): OK mina '" + _probeMine.name +
                                  "': detonó al contacto (impulso al proxy; velocidad tras el golpe " +
                                  _probeHull.linearVelocity.ToString("F2") + " m/s) y quedó desactivada.");
                        FinishProbes();
                        return;
                    }
                    if (Time.realtimeSinceStartup > _probeDeadline)
                    {
                        // Diagnóstico: ¿sigue la mina donde se plantó y sigue el
                        // casco encima, o algo las separó?
                        Collider mineCollider = _probeMine.GetComponent<Collider>();
                        Collider hullCollider = _probeHull.GetComponent<Collider>();
                        float gap = mineCollider != null && hullCollider != null
                            ? mineCollider.bounds.min.y - hullCollider.bounds.max.y
                            : float.NaN;
                        Debug.LogError("OceanMapPlayValidation (6a): FALLO mina '" + _probeMine.name +
                                       "': no detonó en " + MineProbeTimeout + " s de contacto con el casco. " +
                                       "Diagnóstico: mina en " + _probeMine.transform.position.ToString("F1") +
                                       " (activa: " + _probeMine.gameObject.activeSelf + "), casco en " +
                                       _probeHull.position.ToString("F1") + " con velocidad " +
                                       _probeHull.linearVelocity.ToString("F2") + " m/s; hueco collider-collider " +
                                       gap.ToString("F1") + " m.");
                        FinishProbes();
                    }
                    return;
            }
        }

        /// <summary>
        /// Teletransporta el casco a media agua para sondar la corriente
        /// vertical. El casco llega al techo de los confines del mapa
        /// (MapPosition.y ≈ +10) y el motor le anula la velocidad vertical ahí:
        /// a esa altura el empuje vertical no es medible. A y = −60 el confín
        /// está a 70 m y la corriente puede acelerar libremente. La posición se
        /// fija tras un ciclo de física para que SubmarineFrame re-anclare el
        /// mundo antes de recolocar el volumen sobre el casco.
        /// </summary>
        private static void BeginVerticalTeleport()
        {
            CurrentVolume[] volumes = Object.FindObjectsByType<CurrentVolume>(FindObjectsInactive.Exclude);
            _probeCurrent = null;
            foreach (CurrentVolume volume in volumes)
            {
                if (Mathf.Abs(volume.Force.y) > 0.1f)
                {
                    _probeCurrent = volume;
                    break;
                }
            }

            if (_probeCurrent == null)
            {
                Debug.LogError("OceanMapPlayValidation (6a): no hay corriente vertical en el mapa.");
                BeginMineProbe();
                return;
            }

            Vector3 position = _probeHull.position;
            _probeHull.position = new Vector3(position.x, -60f, position.z);
            _probeHull.linearVelocity = Vector3.zero;
            _probeHull.angularVelocity = Vector3.zero;
            _probeDeadline = Time.realtimeSinceStartup + 0.6f;
            _probePhase = 2;
            _probesTotal++;
            Debug.Log("OceanMapPlayValidation (6a): casco teletransportado a y -60 para sondar la " +
                      "corriente vertical fuera de los confines; esperando al marco de referencia.");
        }

        /// <summary>Tras el teletransporte, recoloca la vertical sobre el casco y mide.</summary>
        private static void BeginVerticalMeasure()
        {
            _probeForceDirection = _probeCurrent.transform.TransformDirection(_probeCurrent.Force).normalized;
            _probeCurrent.transform.position = _probeHull.position;
            _probeHull.linearVelocity = Vector3.zero;
            _probeHull.angularVelocity = Vector3.zero;
            _probeDeadline = Time.realtimeSinceStartup + CurrentProbeSeconds;
            _probePhase = 3;
            Debug.Log("OceanMapPlayValidation (6a): sondendo corriente vertical '" +
                      _probeCurrent.name + "' con fuerza " + _probeCurrent.Force.ToString("F2") +
                      " sobre el casco en " + _probeHull.position.ToString("F1") + ".");
        }

        private static void FinishProbes()
        {
            _probePhase = 0;
            if (_probesTotal > 0 && _probesOk == _probesTotal)
                Debug.Log("OceanMapPlayValidation (6a): sondas funcionales completadas (" + _probesOk + "/" +
                          _probesTotal + " OK). Corrientes y minas interactúan con el casco.");
            else if (_probesTotal > 0)
                Debug.LogError("OceanMapPlayValidation (6a): sondas con fallos (" + _probesOk + "/" +
                                _probesTotal + " OK).");

            Debug.Log("OceanMapPlayValidation: " + _captured + " capturas del periscopio listas en " +
                      OutputFolder + ".");
            _finishing = true;
            EditorApplication.isPlaying = false;
        }

        private static Transform FindPeriscopeHead()
        {
            PeriscopeStation[] stations = Object.FindObjectsByType<PeriscopeStation>(FindObjectsInactive.Include);
            foreach (PeriscopeStation station in stations)
            {
                Transform head = station.transform.Find("Cabeza");
                if (head != null) return head;
            }
            return null;
        }

        private static Camera FindPeriscopeCamera()
        {
            Camera[] cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include);
            foreach (Camera cam in cameras)
            {
                if (cam.name == "CamaraPeriscopio") return cam;
            }
            return null;
        }
    }
}
