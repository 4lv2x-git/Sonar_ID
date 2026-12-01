using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Validación del hito 5 (persona B) sin mando ni playtest manual: entra en
    /// PLAY sobre `Bootstrap`, espera al interior aditivo y comprueba, contra los
    /// sistemas reales de la escena, las reglas del AGENTS §5 y del README:
    /// clasificación leve/grave/extremo, punto de contacto → sala con la geometría
    /// del proxy, los cinco efectos por sala, la fuga y el agua en ambos modos con
    /// el ajuste bloqueado, la reparación con chapa y las dos derrotas.
    /// No guarda escenas ni assets: solo lee y llama a la API pública de los
    /// sistemas. Deja el resultado en el log y sale con código 1 si algo falla.
    ///
    /// Entrada por lotes (SIN -quit: el ciclo de play lo cierra todo):
    /// -executeMethod SonarCrew.EditorTools.Hito5Validation.RunBatchPlay
    /// </summary>
    public static class Hito5Validation
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string WaterConfigPath = "Assets/Data/WaterConfig.asset";

        private const float InteriorTimeout = 60f;
        private const float WaterRiseWait = 1.2f;

        private static int _checks;
        private static int _failures;
        private static int _alarms;
        private static int _phase;
        private static float _startTime;
        private static float _phaseStart;
        private static bool _finished;
        private static bool _listening;

        private static DamageSystem _damage;
        private static IntegrityState _integrity;
        private static FloodingSystem _flooding;
        private static DamageConfig _config;
        private static WaterConfig _water;
        private static GrappleHook _hook;
        private static WheelStation _wheel;
        private static PeriscopeStation _periscope;
        private static SonarStation _sonar;
        private static EngineRoomFailure _engineRoom;
        private static EngineStation _engine;
        private static PowerSystem _power;
        private static MapTableStation _map;
        private static float _waterBeforeRepair;
        private static int _platesBeforeRepair;

        [MenuItem("SonarCrew/Hito 5 (persona B)/Validar reglas", false, 51)]
        public static void RunBatchPlay()
        {
            _checks = 0;
            _failures = 0;
            _alarms = 0;
            _phase = 0;
            _finished = false;

            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Tick;
            _startTime = Time.realtimeSinceStartup;
            _phaseStart = _startTime;

            if (!_listening)
            {
                GameEvents.AlarmRaised += OnAlarm;
                _listening = true;
            }

            Debug.Log("[Hito 5] Validación: entrando en PLAY.");
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode || !_finished) return;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.update -= Tick;
            if (_listening)
            {
                GameEvents.AlarmRaised -= OnAlarm;
                _listening = false;
            }

            int code = _failures > 0 ? 1 : 0;
            Debug.Log("[Hito 5] Validación terminada: " + (_checks - _failures) + "/" + _checks +
                      " comprobaciones OK, " + _failures + " fallos.");
            EditorApplication.Exit(code);
        }

        private static void OnAlarm() => _alarms++;

        private static void Tick()
        {
            if (_finished || !EditorApplication.isPlaying || EditorApplication.isPaused) return;

            switch (_phase)
            {
                case 0:
                    if (!TryBind())
                    {
                        if (Time.realtimeSinceStartup - _startTime > InteriorTimeout)
                        {
                            Fail("los sistemas del hito 5 no aparecieron en " + InteriorTimeout + " s");
                            Finish();
                        }
                        return;
                    }

                    RunRules();
                    RunMapping();
                    RunLeakVisualChecks();
                    _phase = 1;
                    _phaseStart = Time.time;
                    return;

                case 1:
                    if (Time.time - _phaseStart < WaterRiseWait) return;
                    RunLightDamage();
                    _phase = 2;
                    _phaseStart = Time.time;
                    return;

                case 2:
                    if (Time.time - _phaseStart < WaterRiseWait) return;
                    RunSevereDamage();
                    _phase = 3;
                    _phaseStart = Time.time;
                    return;

                case 3:
                    if (Time.time - _phaseStart < WaterRiseWait) return;
                    RunWaterChecks();
                    RunRepairAndDefeat();
                    Finish();
                    return;
            }
        }

        // ------------------------------------------------------------- enlace

        private static bool TryBind()
        {
            if (_damage == null) _damage = FindFirst<DamageSystem>();
            if (_integrity == null && !ServiceLocator.TryGet(out _integrity)) return false;
            if (_flooding == null && !ServiceLocator.TryGet(out _flooding)) return false;
            if (_damage == null || _damage.Config == null) return false;

            _config = _damage.Config;
            _water = _flooding.Config;
            if (_water == null)
            {
                _water = AssetDatabase.LoadAssetAtPath<WaterConfig>(WaterConfigPath);
                if (_water == null) return false;
            }

            _hook = FindFirst<GrappleHook>();
            _wheel = FindFirst<WheelStation>();
            _periscope = FindFirst<PeriscopeStation>();
            _sonar = FindFirst<SonarStation>();
            _engineRoom = FindFirst<EngineRoomFailure>();
            _engine = FindFirst<EngineStation>();
            _power = FindFirst<PowerSystem>();
            _map = FindFirst<MapTableStation>();

            Check(_integrity != null, "el interior tiene IntegrityState");
            Check(_flooding != null, "el interior tiene FloodingSystem");
            Check(_flooding.PlateCapacity > 0, "hay chapas configuradas");
            Check(_hook != null && _wheel != null && _periscope != null && _sonar != null,
                "las estaciones del interior están cableadas");
            Check(_engineRoom != null && _engine != null && _power != null && _map != null,
                "los sistemas de sala están cableados");
            return true;
        }

        // -------------------------------------------------- reglas sin escena

        private static void RunRules()
        {
            DamageConfig config = _config;

            Check(config.Classify(config.lightImpulse * 0.5f) == DamageLevel.None,
                "un impulso por debajo del umbral no hace daño");
            Check(config.Classify(config.lightImpulse) == DamageLevel.Leve, "el umbral leve clasifica leve");
            Check(config.Classify(config.severeImpulse) == DamageLevel.Grave, "el umbral grave clasifica grave");
            Check(config.Classify(config.extremeImpulse) == DamageLevel.Extremo, "el umbral extremo clasifica extremo");

            var dry = new FloodingModel(false);
            dry.Step(10f, _water);
            Check(dry.Level == 0f, "el casco seco no genera agua");

            dry.OpenLeak(HullZone.Mandos);
            dry.Step(10f, _water);
            Check(dry.Level > 0f, "una fuga abierta sube el nivel de agua");

            dry.CloseLeak(HullZone.Mandos);
            float before = dry.Level;
            dry.Step(10f, _water);
            Check(dry.Level < before, "en el modo por defecto el agua baja sin fugas");

            var never = new FloodingModel(true);
            never.OpenLeak(HullZone.Mandos);
            never.Step(10f, _water);
            float raised = never.Level;
            never.CloseLeak(HullZone.Mandos);
            never.Step(10f, _water);
            Check(Mathf.Approximately(never.Level, raised), "en el modo 'nunca baja' el agua se mantiene");

            never.SetLevel(1f);
            Check(never.IsFlooded, "el nivel máximo es inundación");

            var locked = new FloodingModel(false);
            Check(locked.SetMode(true) && locked.NeverFalls, "el modo se puede elegir antes de empezar");
            locked.Lock();
            Check(!locked.SetMode(false) && locked.NeverFalls, "el ajuste del agua queda bloqueado al empezar");
        }

        // ------------------------------------------------- punto → sala real

        private static void RunMapping()
        {
            HullZoneMarker[] markers = Object.FindObjectsByType<HullZoneMarker>(FindObjectsInactive.Exclude);
            Check(markers.Length == 5, "el proxy tiene cinco volúmenes de sala");

            foreach (HullZoneMarker marker in markers)
            {
                Collider volume = marker.GetComponent<Collider>();
                if (volume == null) continue;
                HullZone resolved = _damage.ResolveZone(volume.bounds.center);
                Check(resolved == marker.Zone, "el centro de " + marker.Zone + " se resuelve a su sala");
            }
        }

        // --------------------------------------------------- daño en partida

        /// <summary>
        /// Daño leve: alarma sin tocar la integridad. Va en su propia fase porque el
        /// DamageSystem guarda medio segundo por sala y el golpe grave de la misma
        /// sala no debe caer dentro de esa guarda.
        /// </summary>
        private static void RunLightDamage()
        {
            int alarmsBefore = _alarms;
            DamageLevel light = _damage.ResolveImpact(MarkerCenter(HullZone.Gancho),
                _config.lightImpulse + 0.1f);
            Check(light == DamageLevel.Leve, "un golpe leve se registra como leve");
            Check(_integrity.GetDamage(HullZone.Gancho) == DamageLevel.None, "el daño leve no toca la integridad");
            Check(_alarms > alarmsBefore, "el daño leve suena la alarma");
        }

        /// <summary>Grave en las cuatro salas restantes: fuga y pérdida de función de cada una.</summary>
        private static void RunSevereDamage()
        {
            // Gancho: se suelta cable de prueba y el daño debe retraerlo. El cable se
            // queda siempre a más de 2 m del tesoro para no recuperarlo por accidente.
            bool measured = _hook.TryGetTreasureDistance(out float toTreasure);
            bool probeOk = measured && toTreasure > 2.2f;
            if (probeOk)
            {
                _hook.SetDepth(Mathf.Clamp(toTreasure - 2f, 0.4f, 2f));
                Check(_hook.Depth > 0.3f, "el cabestrante suelta cable de prueba");
            }
            else
            {
                Debug.LogWarning("[Hito 5] No se prueba la retracción del gancho: " +
                                 (measured ? "el tesoro está a " + toTreasure.ToString("0.00") +
                                             " m y se recuperaría al soltar cable"
                                           : "no se pudo medir la distancia al tesoro"));
            }

            DamageLevel grave = _damage.ResolveImpact(MarkerCenter(HullZone.Gancho),
                _config.severeImpulse + 0.1f);
            Check(grave == DamageLevel.Grave, "un golpe por encima del umbral grave se registra como grave");
            Check(_integrity.GetDamage(HullZone.Gancho) == DamageLevel.Grave, "el daño grave queda en la sala");
            Check(_flooding.HasLeak(HullZone.Gancho), "el daño grave abre una fuga");
            if (probeOk)
                Check(Mathf.Approximately(_hook.Depth, 0f), "el gancho se retrae solo con daño grave");

            // Grave en sensores: el sónar deja de funcionar.
            _damage.ResolveImpact(MarkerCenter(HullZone.Sensores), _config.severeImpulse + 0.1f);
            Check(!_sonar.IsOperational, "el sónar deja de funcionar con daño grave en sensores");

            // Grave en máquinas: se elige paro del motor o fallo eléctrico.
            _damage.ResolveImpact(MarkerCenter(HullZone.Maquinas), _config.severeImpulse + 0.1f);
            Check(_engineRoom.LastMode != EngineRoomFailure.FailureMode.None,
                "el daño grave en máquinas elige paro o fallo eléctrico");
            if (_engineRoom.LastMode == EngineRoomFailure.FailureMode.EngineStall)
                Check(!_engine.MotorAvailable, "el paro completo deja el motor sin arrancar");
            else
                Check(_power.FailureActive, "el fallo eléctrico deja la red averiada");

            // Grave en mandos: ni timón ni rotación del periscopio.
            _damage.ResolveImpact(MarkerCenter(HullZone.Mandos), _config.severeImpulse + 0.1f);
            Check(_wheel.IsLocked, "el timón queda bloqueado con daño grave en mandos");
            Check(_periscope.IsLocked, "el periscopio no rota con daño grave en mandos");
        }

        /// <summary>El agua acumulada y el bloqueo del ajuste, ya con las fugas abiertas.</summary>
        private static void RunWaterChecks()
        {
            Check(_flooding.OpenLeaks >= 4, "cada sala dañada mantiene su fuga abierta");
            Check(_flooding.WaterLevel > 0f, "el agua sube con las fugas abiertas");
            Check(_flooding.ModeLocked, "el modo de agua está bloqueado en partida");
            Check(!_flooding.SetModeBeforeStart(!_flooding.WaterNeverFalls),
                "no se puede cambiar el modo de agua durante la partida");

            RepairPoint mandos = FindRepairPoint(HullZone.Mandos);
            LeakJet jet = mandos != null ? mandos.GetComponentInChildren<LeakJet>(true) : null;
            Check(jet != null && jet.IsLeaking, "el chorro sale por la fuga de la sala dañada");
        }

        /// <summary>
        /// Reparación sostenida: mantener el botón avanza la reparación, soltarlo
        /// pierde el avance y completar los segundos cierra la fuga y devuelve la
        /// función a la sala.
        /// </summary>
        private static void RunSustainedRepairChecks()
        {
            RepairPoint leak = FindRepairPoint(HullZone.Mandos);
            Check(leak != null, "hay un punto de fuga en la sala de mandos");
            if (leak == null) return;

            CrewController crew = Object.FindFirstObjectByType<CrewController>(FindObjectsInactive.Include);
            Check(crew != null, "hay un tripulante para la prueba de reparación");
            Check(Mathf.Abs(leak.RepairSeconds - 5f) < 0.01f,
                "la reparación pide " + leak.RepairSeconds.ToString("0.0") + " s");

            leak.Hold(crew, leak.RepairSeconds * 0.6f);
            Check(leak.NeedsRepair && leak.Progress01 > 0.5f && leak.Progress01 < 1f,
                "mantener el botón avanza la reparación sin completarla");
            leak.Cancel();
            Check(leak.Progress01 <= 0f, "al soltar el botón se pierde el avance");

            RepairPoint other = FindRepairPoint(HullZone.Sensores);
            Check(other != null && other.NeedsRepair, "hay otra sala dañada para completar la reparación");
            if (other == null || !other.NeedsRepair) return;

            bool done = false;
            for (float step = 0f; step < other.RepairSeconds * 1.5f && !done; step += 0.25f)
                done = other.Hold(crew, 0.25f);

            Check(done, "mantener el botón los segundos completos cierra la fuga");
            Check(_integrity.GetDamage(HullZone.Sensores) == DamageLevel.None,
                "la reparación sostenida deja la sala sin daño");
            Check(!other.NeedsRepair, "la marca de la fuga se apaga al reparar");

            LeakJet repaired = other.GetComponentInChildren<LeakJet>(true);
            Check(repaired == null || !repaired.IsLeaking, "el chorro de la fuga reparada se corta");
        }

        /// <summary>
        /// Fugas del interior: cada sala tiene su punto de reparación con un chorro
        /// de agua (antes era un bloque naranja) y los chorros arrancan apagados con
        /// el casco sano.
        /// </summary>
        private static void RunLeakVisualChecks()
        {
            int points = 0;
            int leaking = 0;
            foreach (HullZone zone in new[]
                     { HullZone.Mandos, HullZone.Sensores, HullZone.Maquinas, HullZone.Informacion, HullZone.Gancho })
            {
                RepairPoint point = FindRepairPoint(zone);
                Check(point != null, "hay punto de fuga en la sala " + zone);
                if (point == null) continue;

                points++;
                LeakJet jet = point.GetComponentInChildren<LeakJet>(true);
                Check(jet != null, "la fuga de " + zone + " es un chorro de agua");
                if (jet != null && jet.IsLeaking) leaking++;
            }

            Check(points == 5, "las cinco salas tienen su fuga (" + points + ")");
            Check(leaking == 0, "los chorros arrancan apagados con el casco sano (" + leaking + ")");
        }

        private static RepairPoint FindRepairPoint(HullZone zone)
        {
            RepairPoint[] points = Object.FindObjectsByType<RepairPoint>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (RepairPoint point in points)
                if (point != null && point.Zone == zone) return point;
            return null;
        }

        private static void RunRepairAndDefeat()
        {
            RunSustainedRepairChecks();

            // Reparar con chapa: cierra la fuga y restaura la función, sin bajar el agua.
            _platesBeforeRepair = _flooding.Plates;
            _waterBeforeRepair = _flooding.WaterLevel;
            bool repaired = _flooding.TryRepair(HullZone.Mandos);
            Check(repaired, "la fuga de mandos se repara con una chapa");
            Check(_flooding.Plates == _platesBeforeRepair - 1, "la reparación consume una chapa");
            Check(!_flooding.HasLeak(HullZone.Mandos), "la chapa cierra la fuga");
            Check(_integrity.GetDamage(HullZone.Mandos) == DamageLevel.None, "la chapa deja la sala sin daño");
            Check(!_wheel.IsLocked && !_periscope.IsLocked, "la reparación restaura timón y periscopio");
            Check(_flooding.WaterLevel >= _waterBeforeRepair - 0.001f,
                "la chapa no reduce el agua ya acumulada");

            // Grave en información: el mapa pierde fiabilidad.
            _damage.ResolveImpact(MarkerCenter(HullZone.Informacion), _config.severeImpulse + 0.1f);
            Check(_map.HasSevereDamage, "el mapa queda con información no fiable");

            // Extremo: derrota inmediata.
            DamageLevel extreme = _damage.ResolveImpact(MarkerCenter(HullZone.Mandos),
                _config.extremeImpulse + 1f);
            Check(extreme == DamageLevel.Extremo, "un impulso por encima del umbral extremo es extremo");
            Check(_integrity.IsDefeated, "el daño extremo derrota la partida");
            Check(_integrity.DefeatReason == DefeatReason.ExtremeDamage, "la derrota es por daño extremo");
            Check(ServiceLocator.TryGet(out GameFlow flow) && flow.State == GameState.Defeat,
                "GameFlow pasa a derrota");
        }

        // ---------------------------------------------------------- auxiliares

        private static Vector3 MarkerCenter(HullZone zone)
        {
            foreach (HullZoneMarker marker in Object.FindObjectsByType<HullZoneMarker>(FindObjectsInactive.Exclude))
            {
                if (marker.Zone != zone) continue;
                Collider volume = marker.GetComponent<Collider>();
                if (volume != null) return volume.bounds.center;
            }

            Fail("no hay volumen para la sala " + zone);
            return Vector3.zero;
        }

        private static T FindFirst<T>() where T : Object
        {
            T[] found = Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);
            return found.Length > 0 ? found[0] : null;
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
                Debug.Log("[Hito 5][OK] " + description);
                return;
            }

            Fail(description);
        }

        private static void Fail(string description)
        {
            _failures++;
            Debug.LogError("[Hito 5][FALLO] " + description);
        }
    }
}
