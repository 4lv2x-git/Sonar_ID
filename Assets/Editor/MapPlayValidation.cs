using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Validación en Play del mapa jugable (petición de esta sesión): el mapa y la
    /// sala estática se quedan quietos, solo navega el casco, la sala no está dentro
    /// del perímetro jugable y el periscopio viaja con el casco. Después provoca una
    /// colisión real contra un obstáculo del mapa y comprueba que llega al
    /// `DamageSystem` y deja la sala dañada.
    /// Menú: SonarCrew > Mapa > Validar colisiones.
    /// Entrada por lotes (sin -quit): -executeMethod SonarCrew.EditorTools.MapPlayValidation.RunBatchPlay
    /// </summary>
    public static class MapPlayValidation
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string MapSceneName = "OceanMap";
        private const string InteriorSceneName = "SubmarineInterior";
        private const string WorldRootName = "WorldRoot";
        private const string MapRootName = "MapRoot";
        private const string SubmarineName = "Submarine";

        private const float MapTimeout = 90f;
        private const float DriveSpeed = 6f;
        private const float ProbeDriveTime = 0.5f;
        private const float ImpactTimeout = 8f;
        private const float ObstacleRadius = 250f;

        private static int _checks;
        private static int _failures;
        private static int _phase;
        private static float _startTime;
        private static float _phaseStart;
        private static bool _finished;
        private static bool _listening;

        private static SubmarineProxy _proxy;
        private static Rigidbody _body;
        private static ISubmarinePose _pose;
        private static IntegrityState _integrity;
        private static GameObject _probeObstacle;
        private static Collider _referenceCollider;

        private static Vector3 _driveDirection;
        private static Vector3 _referenceBefore;
        private static Vector3 _proxyBefore;
        private static Vector3 _mapPositionBefore;
        private static Vector3 _worldPositionBefore;
        private static Quaternion _worldRotationBefore;
        private static int _impacts;
        private static DamageLevel _impactLevel;

        [MenuItem("SonarCrew/Mapa/Validar colisiones", false, 71)]
        public static void RunBatchPlay()
        {
            _checks = 0;
            _failures = 0;
            _phase = 0;
            _finished = false;
            _impacts = 0;
            _impactLevel = DamageLevel.None;

            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Tick;
            _startTime = Time.realtimeSinceStartup;
            _phaseStart = _startTime;

            if (!_listening)
            {
                GameEvents.HullImpacted += OnHullImpacted;
                _listening = true;
            }

            Debug.Log("[Mapa] Validación: entrando en PLAY.");
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode || !_finished) return;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.update -= Tick;
            if (_listening)
            {
                GameEvents.HullImpacted -= OnHullImpacted;
                _listening = false;
            }

            Debug.Log("[Mapa] Validación terminada: " + (_checks - _failures) + "/" + _checks +
                      " comprobaciones OK, " + _failures + " fallos.");
            EditorApplication.Exit(_failures > 0 ? 1 : 0);
        }

        private static void OnHullImpacted(float impulse, Vector3 point, HullZone zone, DamageLevel level)
        {
            _impacts++;
            if (level > _impactLevel) _impactLevel = level;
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
                            Fail("el mapa o los sistemas no aparecieron en " + MapTimeout + " s");
                            Finish();
                        }
                        return;
                    }

                    // Margen para que el mapa termine su Start y se parente bajo el WorldRoot.
                    _phase = 1;
                    _phaseStart = Time.time;
                    return;

                case 1:
                    if (Time.time - _phaseStart < 0.5f) return;
                    RunStructuralChecks();
                    _phase = 2;
                    _phaseStart = Time.time;
                    return;

                case 2:
                    // Medición: acercarse recto al obstáculo de referencia.
                    if (Time.time - _phaseStart < 0.1f) return;
                    HoldVelocity(_driveDirection);
                    if (Time.time - _phaseStart < ProbeDriveTime) return;
                    RunDriveChecks();
                    ReleaseVelocity();
                    SpawnProbeObstacle();
                    _phase = 3;
                    _phaseStart = Time.time;
                    return;

                case 3:
                    HoldVelocity(_driveDirection);
                    if (_impacts > 0)
                    {
                        RunImpactChecks();
                        Finish();
                        return;
                    }

                    if (Time.time - _phaseStart > ImpactTimeout)
                    {
                        Fail("el casco no llegó a chocar con el obstáculo de prueba en " + ImpactTimeout + " s");
                        Finish();
                    }
                    return;
            }
        }

        // --------------------------------------------------------------- enlace

        private static bool TryBind()
        {
            if (_proxy == null) _proxy = Object.FindFirstObjectByType<SubmarineProxy>();
            if (_body == null && _proxy != null) _body = _proxy.GetComponent<Rigidbody>();
            if (_integrity == null && !ServiceLocator.TryGet(out _integrity)) return false;
            if (!ServiceLocator.TryGet(out _pose)) return false;

            Scene map = SceneManager.GetSceneByName(MapSceneName);
            return _proxy != null && _body != null && map.IsValid() && map.isLoaded;
        }

        // ---------------------------------------------------------- estructural

        private static void RunStructuralChecks()
        {
            Scene map = SceneManager.GetSceneByName(MapSceneName);
            Check(map.IsValid() && map.isLoaded, "el mapa está cargado en la partida");

            Transform worldRoot = FindWorldRoot();
            Check(worldRoot != null, "hay WorldRoot en Bootstrap");

            Transform mapRoot = FindMapRoot(map, worldRoot);
            Check(mapRoot != null, "el mapa tiene su raíz MapRoot");
            Check(mapRoot != null && worldRoot != null && mapRoot.parent == worldRoot,
                "la raíz del mapa cuelga del WorldRoot");
            if (mapRoot == null || worldRoot == null) return;

            // El mundo no debe moverse: solo navega el casco.
            _worldPositionBefore = worldRoot.position;
            _worldRotationBefore = worldRoot.rotation;

            CheckRoomOutsideMap(mapRoot);

            int obstacles = CountObstacles(_proxy.transform.position, ObstacleRadius);
            Check(obstacles >= 5,
                "hay obstáculos con collider alrededor del casco (" + obstacles + " en " + ObstacleRadius + " m)");

            CheckPeriscopeOnHull();

            _referenceCollider = FindReferenceCollider(_proxy.transform.position, 30f);
            Check(_referenceCollider != null, "hay un obstáculo de referencia lejos del casco para medir");

            float nearest = NearestObstacleDistance(_proxy.transform.position);
            float floor = DistanceToFloor();
            Debug.Log("[Mapa] Obstáculo más cercano a " + nearest.ToString("0.0") + " m · fondo a " +
                      (floor < 0f ? "más de 400 m" : floor.ToString("0.0") + " m") +
                      " · obstáculos en " + ObstacleRadius + " m: " + obstacles +
                      " · MapPosition " + _pose.MapPosition.ToString("0.0"));

            if (_referenceCollider == null) return;

            _driveDirection = (_referenceCollider.bounds.center - _proxy.transform.position);
            _driveDirection.y = 0f;
            _driveDirection = _driveDirection.sqrMagnitude > 0.01f ? _driveDirection.normalized : Vector3.forward;

            _referenceBefore = _referenceCollider.bounds.center;
            _proxyBefore = _proxy.transform.position;
            _mapPositionBefore = _pose.MapPosition;
        }

        /// <summary>La sala estática no puede quedar dentro del perímetro jugable del mapa.</summary>
        private static void CheckRoomOutsideMap(Transform mapRoot)
        {
            Scene interior = SceneManager.GetSceneByName(InteriorSceneName);
            if (!interior.IsValid() || !interior.isLoaded)
            {
                Fail("la escena del interior no está cargada");
                return;
            }

            GameObject[] roots = interior.GetRootGameObjects();
            if (roots.Length == 0)
            {
                Fail("la escena del interior no tiene raíz");
                return;
            }

            Vector3 roomDesign = roots[0].transform.position - mapRoot.position;
            Bounds play = ReadPlayBounds();

            Debug.Log("[Mapa] Sala estática en coordenadas de diseño " + roomDesign.ToString("0.0") +
                      " · perímetro jugable " + play.min.ToString("0") + " … " + play.max.ToString("0"));

            Check(!play.Contains(roomDesign),
                "la sala estática queda fuera del perímetro jugable del mapa");
            Check(play.Contains(_pose.MapPosition),
                "el casco arranca dentro del perímetro jugable (" + _pose.MapPosition.ToString("0.0") + ")");
        }

        /// <summary>El periscopio está montado en el casco: gira y se mueve con él, sin dibujar interior ni casco.</summary>
        private static void CheckPeriscopeOnHull()
        {
            PeriscopeRig rig = _proxy.GetComponentInChildren<PeriscopeRig>(true);
            Check(rig != null, "el periscopio cuelga del casco");
            Camera view = rig != null ? rig.ViewCamera : null;
            Check(view != null, "el periscopio tiene cámara");

            Check(rig != null && rig.transform.IsChildOf(_proxy.transform),
                "la vista del periscopio viaja con el casco y no con la sala");

            Check(view != null && view.cullingMask == LayerMask.GetMask("World", "Hazard"),
                "la vista del periscopio dibuja solo el mapa, nunca el interior ni el casco");

            if (view == null) return;
            float height = view.transform.position.y - _proxy.transform.position.y;
            Check(height > 0.9f && height < 3f,
                "la cámara está por encima del casco y no a mucha altura (" + height.ToString("0.00") + " m)");
        }

        private static Bounds ReadPlayBounds()
        {
            SubmarineMotor motor = Object.FindFirstObjectByType<SubmarineMotor>();
            if (motor == null) return new Bounds(Vector3.zero, Vector3.zero);

            SerializedObject serialized = new SerializedObject(motor);
            SerializedProperty property = serialized.FindProperty("worldBounds");
            return property != null ? property.boundsValue : new Bounds(Vector3.zero, Vector3.zero);
        }

        // --------------------------------------------------------------- medida

        /// <summary>
        /// El mapa se queda quieto y el casco avanza de verdad: el desplazamiento
        /// físico del casco y el de MapPosition tienen que coincidir, el obstáculo de
        /// referencia no puede haberse movido y el casco tiene que acercarse a él.
        /// </summary>
        private static void RunDriveChecks()
        {
            Vector3 proxyMoved = _proxy.transform.position - _proxyBefore;
            Vector3 mapMoved = _pose.MapPosition - _mapPositionBefore;

            Debug.Log("[Mapa] Navegación en " + ProbeDriveTime.ToString("0.0") + " s: casco " +
                      proxyMoved.magnitude.ToString("0.00") + " m · MapPosition " + mapMoved.magnitude.ToString("0.00") +
                      " m · MapPosition final " + _pose.MapPosition.ToString("0.0"));

            float expected = DriveSpeed * ProbeDriveTime;
            Check(proxyMoved.magnitude > expected * 0.5f && proxyMoved.magnitude < expected * 1.5f,
                "el casco navega por el mapa (" + proxyMoved.magnitude.ToString("0.00") + " m en " +
                ProbeDriveTime + " s)");
            Check((proxyMoved - mapMoved).magnitude < 0.05f,
                "MapPosition sigue al casco (diferencia " + (proxyMoved - mapMoved).magnitude.ToString("0.000") + " m)");

            if (_referenceCollider != null)
            {
                Vector3 referenceMoved = _referenceCollider.bounds.center - _referenceBefore;
                float approach = Vector3.Distance(_referenceBefore, _proxyBefore) -
                                 Vector3.Distance(_referenceCollider.bounds.center, _proxy.transform.position);
                Debug.Log("[Mapa] Obstáculo de referencia desplazado " + referenceMoved.magnitude.ToString("0.000") +
                          " m · acercamiento al casco " + approach.ToString("0.00") + " m");

                Check(referenceMoved.magnitude < 0.05f, "los obstáculos del mapa están quietos");
                Check(approach > expected * 0.5f, "el casco se acerca al obstáculo que ve");
            }

            Transform worldRoot = FindWorldRoot();
            if (worldRoot == null) return;

            float worldMoved = Vector3.Distance(worldRoot.position, _worldPositionBefore);
            float worldTurned = Quaternion.Angle(worldRoot.rotation, _worldRotationBefore);
            Debug.Log("[Mapa] WorldRoot desplazado " + worldMoved.ToString("0.000") + " m · girado " +
                      worldTurned.ToString("0.000") + "°");

            Check(worldMoved < 0.001f && worldTurned < 0.001f,
                "el WorldRoot no se mueve: el que navega es el casco");
        }

        private static void RunImpactChecks()
        {
            Check(_impacts > 0, "una colisión real del casco llega al DamageSystem");
            Check(_impactLevel >= DamageLevel.Leve, "el impacto registra severidad (" + _impactLevel + ")");

            // El casco lleva cabeceo y escora congelados: el choque no puede volcarlo.
            float tilt = Vector3.Angle(_proxy.transform.up, Vector3.up);
            Debug.Log("[Mapa] Inclinación del casco tras el choque: " + tilt.ToString("0.00") + "°");
            Check(tilt < 1f, "el casco sigue recto después del choque: la física no lo vuelca");

            HullZone worstZone = HullZone.Mandos;
            DamageLevel worst = DamageLevel.None;
            foreach (HullRoom room in _integrity.Rooms)
            {
                if (room == null || room.Damage <= worst) continue;
                worst = room.Damage;
                worstZone = room.Zone;
            }

            if (_impactLevel >= DamageLevel.Grave)
                Check(_integrity.GetDamage(worstZone) >= DamageLevel.Grave,
                    "el impacto grave deja la sala dañada (" + worstZone + ")");
        }

        // ------------------------------------------------------------ auxiliares

        private static void HoldVelocity(Vector3 direction)
        {
            if (_body == null) return;
            _body.linearVelocity = direction * DriveSpeed;
        }

        private static void ReleaseVelocity()
        {
            if (_body != null) _body.linearVelocity = Vector3.zero;
        }

        /// <summary>Obstáculo de prueba en el mapa, 8 m por delante del casco: el casco navega hacia él.</summary>
        private static void SpawnProbeObstacle()
        {
            if (_body == null) return;

            Vector3 forward = _driveDirection;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = _proxy.transform.forward;
                forward.y = 0f;
                forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            }

            _probeObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _probeObstacle.name = "ObstaculoDePrueba";
            _probeObstacle.layer = LayerMask.NameToLayer("World");
            _probeObstacle.transform.localScale = new Vector3(4f, 4f, 0.6f);
            _probeObstacle.transform.rotation = Quaternion.LookRotation(forward);

            Transform worldRoot = FindWorldRoot();
            if (worldRoot != null)
                _probeObstacle.transform.SetParent(worldRoot, true);

            _probeObstacle.transform.position = _proxy.transform.position + forward * 8f;
            _driveDirection = forward;

            Debug.Log("[Mapa] Obstáculo de prueba a 8 m por delante del casco para el choque.");
        }

        private static Transform FindWorldRoot()
        {
            GameObject found = GameObject.Find(WorldRootName);
            return found != null ? found.transform : null;
        }

        /// <summary>
        /// La raíz del mapa deja de ser raíz de escena en cuanto `MapRootAttachment`
        /// la parenta bajo el `WorldRoot`, así que se busca en los dos sitios.
        /// </summary>
        private static Transform FindMapRoot(Scene scene, Transform worldRoot)
        {
            if (worldRoot != null)
            {
                foreach (Transform child in worldRoot)
                    if (child.name == MapRootName) return child;
            }

            if (!scene.IsValid()) return null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == MapRootName) return root.transform;
                Transform found = root.transform.Find(MapRootName);
                if (found != null) return found;
            }
            return null;
        }

        private static int CountObstacles(Vector3 around, float radius)
        {
            int mask = LayerMask.GetMask("World", "Hazard");
            Collider[] hits = Physics.OverlapSphere(around, radius, mask, QueryTriggerInteraction.Collide);
            return hits.Length;
        }

        private static float NearestObstacleDistance(Vector3 from)
        {
            int mask = LayerMask.GetMask("World", "Hazard");
            Collider[] hits = Physics.OverlapSphere(from, ObstacleRadius, mask, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            foreach (Collider hit in hits)
            {
                if (hit == null) continue;
                float distance = Vector3.Distance(from, hit.bounds.ClosestPoint(from));
                if (distance < best) best = distance;
            }
            return best;
        }

        private static Collider FindReferenceCollider(Vector3 from, float minimumDistance)
        {
            int mask = LayerMask.GetMask("World", "Hazard");
            Collider[] hits = Physics.OverlapSphere(from, ObstacleRadius, mask, QueryTriggerInteraction.Collide);
            Collider best = null;
            float bestDistance = float.MaxValue;
            foreach (Collider hit in hits)
            {
                if (hit == null || hit.isTrigger) continue;
                float distance = Vector3.Distance(from, hit.bounds.center);
                if (distance < minimumDistance || distance >= bestDistance) continue;
                bestDistance = distance;
                best = hit;
            }
            return best;
        }

        private static float DistanceToFloor()
        {
            int mask = LayerMask.GetMask("World", "Hazard");
            return Physics.Raycast(_proxy.transform.position, Vector3.down, out RaycastHit hit, 400f, mask,
                QueryTriggerInteraction.Ignore)
                ? hit.distance
                : -1f;
        }

        private static void Finish()
        {
            _finished = true;
            ReleaseVelocity();
            if (_probeObstacle != null)
                Object.Destroy(_probeObstacle);
            EditorApplication.isPlaying = false;
        }

        private static void Check(bool condition, string description)
        {
            _checks++;
            if (condition)
            {
                Debug.Log("[Mapa][OK] " + description);
                return;
            }

            Fail(description);
        }

        private static void Fail(string description)
        {
            _failures++;
            Debug.LogError("[Mapa][FALLO] " + description);
        }
    }
}
