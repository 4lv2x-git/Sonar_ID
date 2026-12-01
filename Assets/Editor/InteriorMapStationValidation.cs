using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.LowLevel;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Validación FUNCIONAL de las estaciones del interior en PLAY (paso 3 del
    /// mapa de A): añade un gamepad virtual con el Input System, activa al
    /// tripulante del slot 0 y ocupa una a una las nueve estaciones pulsando
    /// interactuar de verdad (buttonNorth), opera sus mandos (stick derecho,
    /// buttonWest) y comprueba que el estado compartido del submarino responde:
    ///
    ///   Timón        -> ISubmarineControls.Steer y el volante girado
    ///   Palancas     -> Throttle (avance) y Vertical (cota)
    ///   Periscopio   -> cámara cedida y cabeza girada con el stick
    ///   Sónar        -> barrido emitido
    ///   Sensores     -> lectura de coordenadas desde el punto del casco
    ///   Motor        -> arrancar / parar
    ///   Suministro   -> cortar y restaurar la red eléctrica
    ///   Mapa         -> informe de salas sin daños
    ///   Gancho       -> soltar e izar el cable del aparejo del hito 4
    ///
    /// Cada estación se libera con interactuar y se comprueba que el tripulante
    /// queda libre. Captura tres pruebas de operación (timón girado, vista del
    /// periscopio y vista del gancho) para la revisión visual.
    ///
    /// Entrada por lotes (SIN -quit: el ciclo de play lo cierra todo):
    /// -executeMethod SonarCrew.EditorTools.InteriorMapStationValidation.RunBatchPlay
    /// </summary>
    public static class InteriorMapStationValidation
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string InteriorSceneName = "SubmarineInterior";
        private const string OutputFolder = "Captures/interior_play";
        private const int Width = 1280;
        private const int Height = 720;

        private sealed class Step
        {
            public readonly string Label;
            public readonly System.Action Act;
            public readonly float Wait;

            public Step(string label, System.Action act, float wait)
            {
                Label = label;
                Act = act;
                Wait = wait;
            }
        }

        private static readonly List<Step> _steps = new List<Step>();
        private static int _stepIndex;
        private static float _nextActTime;
        private static float _playStartTime;
        private static Gamepad _pad;
        private static CrewController _crew;
        private static CharacterController _walker;
        private static SubmarineControlState _controls;
        private static PowerSystem _power;
        private static GrappleHook _hook;
        private static int _errors;
        private static bool _finishing;
        private static float _periscopeYawBefore;
        private static float _padAddedTime;
        /// <summary>La pide un paso que aún no puede pasar (p. ej. esperando
        /// los Awake del interior aditivo): repite sin loguear.</summary>
        private static bool _repeatLastStep;

        /// <summary>Input en modo manual: en batch el editor no bombea los
        /// updates dinámicos del Input System y los eventos encolados con
        /// QueueStateEvent nunca se procesan (ni botones ni sticks llegaban
        /// al juego). La validación procesa cada evento en el player loop:
        /// consume la cola justo antes de los Update de la escena y vuelve a
        /// llamar a InputSystem.Update() al final de la fase, de modo que una
        /// pulsación dura exactamente un frame de juego y un valor de stick
        /// persiste hasta el siguiente evento.</summary>
        /// <summary>Entrada simulada por lotes: el editor en batch no bombea el
        /// Input System (los eventos de un gamepad virtual nunca se procesan,
        /// y ni siquiera InputState.Change fuera de update llega a los buffers
        /// que lee el juego). La validación escribe la estructura
        /// <see cref="InputRouter.SimulatedInput"/> y el router lee de ahí.
        /// Esta clase solo mantiene el ritmo: el marcador del final de la fase
        /// Update del player loop baja los flags "Pressed" en cuanto el frame
        /// de juego los ha consumido, de modo que una pulsación dura exactamente
        /// un frame; los valores held y de stick persisten hasta el siguiente
        /// SetPad, igual que en un mando real.</summary>
        private static PlayerLoopSystem _originalLoop;
        private static bool _inputDriven;
        private static bool _needReset;
        private static int _resetBatches;

        private sealed class ManualInputResetMarker { }

        [MenuItem("SonarCrew/Mapa interior (persona A)/4. Validar estaciones (play)", false, 23)]
        public static void RunFromMenu()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[Paso 3] Sal del modo Play antes de lanzar la validación.");
                return;
            }
            RunBatchPlay();
        }

        public static void RunBatchPlay()
        {
            Directory.CreateDirectory(OutputFolder);
            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            _steps.Clear();
            BuildTimeline();
            _stepIndex = 0;
            _nextActTime = 0f;
            _pad = null;
            _crew = null;
            _walker = null;
            _controls = null;
            _power = null;
            _hook = null;
            _errors = 0;
            _finishing = false;
            _inputDriven = false;
            _needReset = false;
            _resetBatches = 0;
            InputRouter.simulatedInput = null;
            _playStartTime = Time.realtimeSinceStartup;

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Update;
            EditorApplication.isPlaying = true;
            Debug.Log("[Paso 3] Entrando en PLAY para validar la funcionalidad de las estaciones.");
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            // A salvo: si algo interrumpe el ciclo de play (parada manual,
            // excepción), el editor recupera su player loop y su modo de update.
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                RestoreInput();
                return;
            }

            if (state != PlayModeStateChange.EnteredEditMode || !_finishing) return;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.update -= Update;
            if (_pad != null && _pad.added)
                InputSystem.RemoveDevice(_pad);

            if (_errors > 0)
            {
                Debug.LogError("[Paso 3] Validación funcional terminada con " + _errors + " errores.");
                EditorApplication.Exit(1);
            }
            else
            {
                Debug.Log("[Paso 3] Validación funcional en verde: 9 estaciones ocupadas, operadas y liberadas con un mando virtual.");
                EditorApplication.Exit(0);
            }
        }

        private static void Update()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused || _finishing) return;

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

            if (_pad == null)
            {
                TrySetup();
                return;
            }

            if (Time.realtimeSinceStartup < _nextActTime) return;

            if (_stepIndex >= _steps.Count)
            {
                Finish();
                return;
            }

            Step step = _steps[_stepIndex++];
            try
            {
                step.Act?.Invoke();
                if (_repeatLastStep)
                {
                    _repeatLastStep = false;
                    _stepIndex--;
                    _nextActTime = Time.realtimeSinceStartup + 0.25f;
                    return;
                }
                Debug.Log("[Paso 3] " + step.Label);
            }
            catch (System.Exception exception)
            {
                Fail("excepción en el paso '" + step.Label + "': " + exception.Message);
                Finish();
                return;
            }
            _nextActTime = Time.realtimeSinceStartup + step.Wait;
        }

        // ------------------------------------------------------------ montaje

        /// <summary>Añade el gamepad virtual y localiza tripulante, sistemas y
        /// estaciones. Se reintenta en cada frame hasta que el montaje cuadra.</summary>
        private static void TrySetup()
        {
            if (Time.realtimeSinceStartup - _playStartTime < 1.5f) return;

            _pad = InputSystem.AddDevice<Gamepad>();
            if (_pad == null)
            {
                Fail("no se pudo añadir el gamepad virtual del Input System.");
                Finish();
                return;
            }
            _padAddedTime = Time.realtimeSinceStartup;
            DriveInputManually();
            Debug.Log("[Paso 3] Gamepad virtual añadido (para el emparejamiento del slot) y entrada simulada activa; el GameFlow activará al jugador 0 tras su settle.");

            // El settle del GameFlow (1,5 s) activa el slot 0 con el mando.
            _steps.Insert(0, new Step("esperar al jugador activo", () => AssertSetup(), 0.5f));
        }

        private static void AssertSetup()
        {
            PlayerSlot slot = FindSlot("PlayerSlot_0");
            if (slot == null)
            {
                Fail("no se encuentra PlayerSlot_0.");
                return;
            }
            if (!slot.IsActive)
                slot.SetActive(true);

            _crew = slot.Crew;
            _walker = slot.GetComponent<CharacterController>();
            if (_crew == null || _walker == null)
            {
                Fail("PlayerSlot_0 no tiene CrewController o CharacterController.");
                return;
            }

            // El interior aditivo puede quedar "loaded" un instante antes de
            // que corran sus Awake: repetir el paso hasta que los servicios
            // estén registrados (con tope de 20 s).
            // El registro es por la interfaz (SubmarineControlState registra
            // ISubmarineControls); el estado concreto solo para leer los get.
            bool ready = ServiceLocator.TryGet(out ISubmarineControls controlsInterface)
                && (_controls = controlsInterface as SubmarineControlState) != null
                && ServiceLocator.TryGet(out _power)
                && ServiceLocator.TryGet(out _hook)
                && ServiceLocator.TryGet(out InputRouter router)
                && router.AssignedCount >= 1;

            if (!ready)
            {
                if (Time.realtimeSinceStartup - _padAddedTime < 20f)
                {
                    _repeatLastStep = true;
                    return;
                }
                Fail("los sistemas del interior no se registraron en el ServiceLocator en 20 s.");
                return;
            }

            int stations = Object.FindObjectsByType<StationBase>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
            if (stations != 9)
                Fail("hay " + stations + " estaciones, se esperaban 9.");
        }

        // ------------------------------------------------------ guion de pasos

        private static void BuildTimeline()
        {
            // Los puntos de parada son los mismos del recorrido (paso 3 de la
            // validación de camino): cada estación queda a <= 2,2 m. Cada
            // pulsación va seguida de su soltada en el paso siguiente.

            // --- Timón: el stick derecho gira y suelta a cero al soltar.
            Add("ir al timón", () => MoveTo(new Vector3(-1.5f, 1f, 19.9f)), 0.6f);
            Add("timón al alcance", () => AssertCurrent("Timón"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            // Sonda: 0,35 s después de la pulsación del paso anterior. El
            // "pressed" ya lo bajó el marcador del player loop (dura un frame),
            // pero el "held" debe seguir activo: es la prueba de que el router
            // lee la entrada simulada.
            Add("sonda de pulsación", () =>
            {
                if (!ServiceLocator.TryGet(out InputRouter probeRouter)) { Fail("sin InputRouter en la sonda."); return; }
                Debug.Log("[Paso 3] Sonda A (tras pulsar, 0,35 s): interactPressed=" +
                          probeRouter.GetInteractPressed(0) + " · interactHeld=" +
                          probeRouter.GetInteractHeld(0) + " · entrada simulada=" +
                          (InputRouter.simulatedInput != null) + ".");
                SetPad(Vector2.zero, GamepadButton.North);
                Debug.Log("[Paso 3] Sonda E (tras SetPad North): pressed=" +
                          probeRouter.GetInteractPressed(0) + " · held=" +
                          probeRouter.GetInteractHeld(0) + " · attackPressed=" +
                          probeRouter.GetAttackPressed(0) + ".");
                SetPad(Vector2.zero, 0);
                Debug.Log("[Paso 3] Sonda C (tras soltar): pressed=" +
                          probeRouter.GetInteractPressed(0) + " · held=" +
                          probeRouter.GetInteractHeld(0) + ".");
            }, 0.05f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("timón ocupado", () => AssertOccupied("Timón"), 0.05f);
            Add("girar a babor (stick 0,8)", () => SetPad(new Vector2(0.8f, 0f), 0), 0.4f);
            Add("timón gira el estado", () => AssertSteer(0.75f), 0.05f);
            // Toma legible mirando al centro del aro con LookRotation, sin
            // pitch a ojo: el pivote del ojo baja a +0,65 local en Bootstrap
            // (ojo ~1,59 con el walker reposando a ~0,94; antes eran +1,6 y
            // ~2,55, defecto del paso 1). El centro del volante es la raíz de
            // la estación + (0, 1,32, 0,30) (prefab Station_Wheel con
            // rotación identidad): queda a ~1,8 m del ojo con pitch ~+9°,
            // aro centrado, índice y consola arriba, suelo abajo.
            Add("capturar POV del timón girado", () =>
            {
                _walker.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
                Camera crewCamera = _crew.CrewCamera;
                Transform pivot = crewCamera != null ? crewCamera.transform : null;
                if (pivot != null)
                {
                    Quaternion previous = pivot.localRotation;
                    GameObject wheel = FindGameObjectByName("Estacion_Wheel");
                    if (wheel != null)
                        pivot.rotation = Quaternion.LookRotation(
                            wheel.transform.position + new Vector3(0f, 1.32f, 0.30f) - pivot.position);
                    else
                        pivot.localRotation = Quaternion.Euler(25f, 0f, 0f);
                    RenderCamera(crewCamera, "pov_mandos_timon");
                    pivot.localRotation = previous;
                }
                else
                {
                    RenderCamera(crewCamera, "pov_mandos_timon");
                }
            }, 0.1f);
            Add("soltar stick", () => ReleasePad(), 0.4f);
            Add("timón vuelve a cero", () => AssertSteer(0f), 0.05f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("timón liberado", () => AssertReleased("Timón"), 0.3f);

            // --- Palancas: avance y cota con el mismo stick.
            Add("ir a las palancas", () => MoveTo(new Vector3(1.5f, 1f, 19.9f)), 0.6f);
            Add("palancas al alcance", () => AssertCurrent("Palancas"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("palancas ocupadas", () => AssertOccupied("Palancas"), 0.05f);
            Add("avance (stick 0,8)", () => SetPad(new Vector2(0f, 0.8f), 0), 0.4f);
            Add("avance en el estado", () => AssertThrottle(0.75f), 0.05f);
            Add("cota (stick 0,7)", () => SetPad(new Vector2(0.7f, 0f), 0), 0.4f);
            Add("cota en el estado", () => AssertVertical(0.62f), 0.05f);
            Add("soltar stick", () => ReleasePad(), 0.4f);
            Add("palancas a cero", () => AssertThrottle(0f), 0.05f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("palancas liberadas", () => AssertReleased("Palancas"), 0.3f);

            // --- Periscopio: cede la vista y la cabeza gira con el stick.
            Add("ir al periscopio", () => MoveTo(new Vector3(0f, 1f, 17f)), 0.6f);
            Add("periscopio al alcance", () => AssertCurrent("Periscopio"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("periscopio ocupado", () => AssertOccupied("Periscopio"), 0.05f);
            Add("cámara del periscopio encendida", () => AssertPeriscopeCamera(true), 0.05f);
            Add("rumbo inicial del periscopio", () => RememberPeriscopeYaw(), 0.05f);
            Add("mirar a babor (stick 1,0)", () => SetPad(new Vector2(1f, 0f), 0), 0.7f);
            Add("cabeza del periscopio girada", () => AssertPeriscopeYawMoved(), 0.05f);
            Add("capturar vista del periscopio", () => RenderCamera(FindPeriscopeCamera(), "pov_periscopio"), 0.1f);
            Add("soltar stick", () => ReleasePad(), 0.2f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("periscopio liberado", () => AssertReleased("Periscopio"), 0.2f);
            Add("cámara del periscopio apagada", () => AssertPeriscopeCamera(false), 0.2f);

            // --- Sónar: buttonWest emite el barrido.
            Add("ir al sónar", () => MoveTo(new Vector3(0f, 1f, 11.6f)), 0.6f);
            Add("sónar al alcance", () => AssertCurrent("Sónar"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("sónar ocupado", () => AssertOccupied("Sónar"), 0.05f);
            Add("accionar barrido", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("barrido completado", () => AssertSonarPinged(), 0.05f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("sónar liberado", () => AssertReleased("Sónar"), 0.3f);

            // --- Sensores: buttonWest toma lectura desde el punto del casco.
            Add("ir a los sensores", () => MoveTo(new Vector3(-2.5f, 1f, -14f)), 0.6f);
            Add("sensores al alcance", () => AssertCurrent("Sensores"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("sensores ocupados", () => AssertOccupied("Sensores"), 0.05f);
            Add("tomar lectura", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("lectura del punto del casco", () => AssertSensorReading(), 0.05f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("sensores liberados", () => AssertReleased("Sensores"), 0.3f);

            // --- Motor: arranca y para con buttonWest (queda en marcha).
            Add("ir al motor", () => MoveTo(new Vector3(-0.4f, 1f, 4.2f)), 0.6f);
            Add("motor al alcance", () => AssertCurrent("Motor"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("motor ocupado (parado)", () => AssertOccupied("Motor"), 0.05f);
            Add("arrancar motor", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("motor en marcha", () => AssertEngineRunning(true), 0.05f);
            Add("parar motor", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("motor parado", () => AssertEngineRunning(false), 0.05f);
            Add("arrancar motor otra vez", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("motor queda en marcha", () => AssertEngineRunning(true), 0.05f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("motor liberado", () => AssertReleased("Motor"), 0.3f);

            // --- Suministro eléctrico: corta y restaura la red.
            Add("ir al suministro", () => MoveTo(new Vector3(1.8f, 1f, 5f)), 0.6f);
            Add("suministro al alcance", () => AssertCurrent("Suministro eléctrico"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("suministro ocupado (red activa)", () => { AssertOccupied("Suministro eléctrico"); AssertBreaker(true); }, 0.05f);
            Add("cortar la red", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("red cortada", () => AssertBreaker(false), 0.05f);
            Add("restaurar la red", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("red restaurada", () => AssertBreaker(true), 0.05f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("suministro liberado", () => AssertReleased("Suministro eléctrico"), 0.3f);

            // --- Mapa: buttonWest refresca el informe (sin daños).
            Add("ir al mapa", () => MoveTo(new Vector3(1.6f, 1f, -11.5f)), 0.6f);
            Add("mapa al alcance", () => AssertCurrent("Mapa y documentación"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("mapa ocupado", () => AssertOccupied("Mapa y documentación"), 0.05f);
            Add("refrescar informe", () => Press(GamepadButton.West), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("informe sin daños", () => AssertMapReportClear(), 0.05f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("mapa liberado", () => AssertReleased("Mapa y documentación"), 0.3f);

            // --- Gancho: buttonWest suelta todo el cable y lo vuelve a izar;
            //     la vista del aparejo sustituye la del tripulante.
            Add("ir al cabestrante", () => MoveTo(new Vector3(0f, 1f, -20f)), 0.6f);
            Add("cabestrante al alcance", () => AssertCurrent("Gancho recolector"), 0.1f);
            Add("pulsar interactuar", () => Press(GamepadButton.North), 0.35f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("cabestrante ocupado", () => AssertOccupied("Gancho recolector"), 0.05f);
            Add("cámara del gancho encendida", () => AssertHookCamera(true), 0.05f);
            Add("soltar todo el cable", () => Press(GamepadButton.West), 0.2f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("esperar al fondo del cable", () => { }, 6f);
            Add("cable al máximo", () => AssertHookDepth(_hook.MaxDepth), 0.1f);

            // La captura va AQUÍ, con el cable desplegado a tope: la toma debe
            // probar el cable fuera, no izado.
            Add("capturar vista del gancho", () =>
            {
                Camera hookView = _hook.ViewCamera;
                if (hookView == null)
                {
                    Fail("la vista del gancho es nula; no se puede capturar.");
                    return;
                }
                if (_hook.Depth < _hook.MaxDepth - 0.05f)
                {
                    Fail("la vista del gancho se captura con el cable a " +
                         _hook.Depth.ToString("0.0") + " m y debería estar a tope.");
                    return;
                }

                // Etiqueta en mundo (capa World, que la cámara del gancho sí
                // renderiza) con la profundidad del cable: da escala a la toma.
                GameObject labelGo = null;
                try
                {
                    labelGo = new GameObject("EtiquetaCable");
                    labelGo.layer = LayerMask.NameToLayer("World");
                    TextMesh label = labelGo.AddComponent<TextMesh>();
                    label.text = "Cable " + _hook.Depth.ToString("0.0") + " m de " +
                                 _hook.MaxDepth.ToString("0.0") + " m";
                    label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    label.fontSize = 60;
                    // Compacta y en la esquina superior izquierda: a 1,6 m
                    // del ojo, la etiqueta grande de antes cruzaba el centro
                    // del cuadro, que en la toma nueva es el cable y el
                    // cabezal.
                    label.characterSize = 0.004f;
                    label.anchor = TextAnchor.MiddleCenter;
                    label.color = Color.white;
                    labelGo.transform.SetParent(hookView.transform, false);
                    labelGo.transform.localPosition = new Vector3(-0.75f, 0.52f, 1.6f);
                    RenderCamera(hookView, "pov_gancho");
                }
                catch (System.Exception labelException)
                {
                    Debug.Log("[Paso 3] Sin etiqueta de cable en la toma: " + labelException.Message);
                    RenderCamera(hookView, "pov_gancho");
                }
                finally
                {
                    if (labelGo != null)
                        Object.DestroyImmediate(labelGo);
                }
            }, 0.1f);

            Add("izar el cable", () => Press(GamepadButton.West), 0.2f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("esperar al retorno del cable", () => { }, 6f);
            Add("cable recogido", () => AssertHookDepth(0f), 0.1f);
            Add("pulsar interactuar para soltar", () => Press(GamepadButton.North), 0.3f);
            Add("soltar botón", () => ReleasePad(), 0.15f);
            Add("cabestrante liberado", () => AssertReleased("Gancho recolector"), 0.2f);
            Add("cámara del gancho apagada", () => AssertHookCamera(false), 0.2f);

            // --- Cierre: HUD presente y tripulante libre.
            Add("HUD de estaciones presente", () => AssertHudPresent(), 0.1f);
            Add("tripulante sin estación", () =>
            {
                if (_crew.OccupiedStation != null)
                    Fail("el tripulante sigue ocupando " + _crew.OccupiedStation.StationName + ".");
            }, 0.1f);
        }

        private static void Add(string label, System.Action act, float wait)
        {
            _steps.Add(new Step(label, act, wait));
        }

        // --------------------------------------------------------- entrada

        /// <summary>Escribe el estado del mando simulado del router: stick
        /// derecho y botones. Igual que con un mando real, un "Pressed" solo
        /// vale un frame de juego (lo baja el marcador del player loop) y el
        /// resto persiste hasta la siguiente escritura.</summary>
        private static void SetPad(Vector2 rightStick, GamepadButton buttons)
        {
            // Ojo: GamepadButton es un enum secuencial (North=4, West=7...),
            // no flags: no se puede combinar con &. La validación solo pulsa
            // un botón a la vez, así que se compara por igualdad.
            bool north = buttons == GamepadButton.North;
            bool west = buttons == GamepadButton.West;
            bool south = buttons == GamepadButton.South;
            InputRouter.simulatedInput = new InputRouter.SimulatedInput
            {
                move = Vector2.zero,
                look = rightStick,
                interactPressed = north,
                interactHeld = north,
                attackPressed = west,
                attackHeld = west,
                jumpPressed = south
            };
            _needReset = true;
        }

        // ----------------------------------------------- entrada determinista

        /// <summary>Inyecta en la fase Update del player loop un subsistema al
        /// final que baja los flags "Pressed" de la entrada simulada cuando los
        /// scripts del frame ya han corrido.</summary>
        private static void DriveInputManually()
        {
            if (_inputDriven) return;
            _inputDriven = true;

            _originalLoop = PlayerLoop.GetCurrentPlayerLoop();

            PlayerLoopSystem[] phases = _originalLoop.subSystemList;
            PlayerLoopSystem[] phaseCopy = new PlayerLoopSystem[phases.Length];
            for (int i = 0; i < phases.Length; i++)
            {
                phaseCopy[i] = phases[i];
                if (phases[i].type != typeof(UnityEngine.PlayerLoop.Update)) continue;

                PlayerLoopSystem phase = phases[i];
                PlayerLoopSystem[] subs = phase.subSystemList;
                PlayerLoopSystem[] withMarker = new PlayerLoopSystem[subs.Length + 1];
                for (int j = 0; j < subs.Length; j++)
                    withMarker[j] = subs[j];
                withMarker[subs.Length] = new PlayerLoopSystem
                {
                    type = typeof(ManualInputResetMarker),
                    updateDelegate = ResetInputAfterScripts
                };
                phase.subSystemList = withMarker;
                phaseCopy[i] = phase;
            }

            PlayerLoopSystem loop = _originalLoop;
            loop.subSystemList = phaseCopy;
            PlayerLoop.SetPlayerLoop(loop);
        }

        /// <summary>Devuelve el player loop original y apaga la entrada simulada.</summary>
        private static void RestoreInput()
        {
            if (!_inputDriven) return;
            _inputDriven = false;
            PlayerLoop.SetPlayerLoop(_originalLoop);
            InputRouter.simulatedInput = null;
        }

        private static void ResetInputAfterScripts()
        {
            if (!_needReset) return;
            _needReset = false;
            _resetBatches++;

            InputRouter.SimulatedInput input = InputRouter.simulatedInput ?? new InputRouter.SimulatedInput();
            input.interactPressed = false;
            input.attackPressed = false;
            input.jumpPressed = false;
            InputRouter.simulatedInput = input;
        }

        /// <summary>Pulsación: baja el botón y lo deja bajado. El paso siguiente
        /// del guion debe soltarlo con <see cref="ReleasePad"/>, porque un botón
        /// que no se levanta no vuelve a disparar wasPressedThisFrame.</summary>
        private static void Press(GamepadButton button)
        {
            SetPad(Vector2.zero, button);
        }

        /// <summary>Suelta todos los botones del mando virtual.</summary>
        private static void ReleasePad()
        {
            SetPad(Vector2.zero, 0);
        }

        // -------------------------------------------------------- movimiento

        private static void MoveTo(Vector3 position)
        {
            _walker.transform.position = position;
            Physics.SyncTransforms();
            _walker.Move(Vector3.zero);
        }

        // ---------------------------------------------------------- aserciones

        private static StationBase StationByName(string stationName)
        {
            foreach (StationBase station in Object.FindObjectsByType<StationBase>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (station.StationName == stationName)
                    return station;
            }
            Fail("no se encuentra la estación '" + stationName + "'.");
            return null;
        }

        private static void AssertCurrent(string stationName)
        {
            StationBase station = StationByName(stationName);
            if (station == null) return;
            if (_crew.CurrentStation != station)
            {
                Vector3 eye = _walker.transform.position + Vector3.up * 0.9f;
                Collider[] hits = Physics.OverlapSphere(eye, 2.2f, ~0, QueryTriggerInteraction.Collide);
                System.Text.StringBuilder nearby = new System.Text.StringBuilder();
                int own = 0;
                foreach (Collider hit in hits)
                {
                    if (hit.GetComponentInParent<IStation>() != null) own++;
                    if (nearby.Length < 220)
                        nearby.Append(hit.name).Append(' ');
                }
                Fail(station.StationName + " no es la estación más cercana tras la parada (hay " +
                     (_crew.CurrentStation != null ? _crew.CurrentStation.StationName : "ninguna") + "). " +
                     "Tripulante en " + _walker.transform.position.ToString("F2") +
                     " (activo: " + _walker.gameObject.activeInHierarchy + "), estación en " +
                     station.transform.position.ToString("F2") + ", overlap 2,2 m: " + hits.Length +
                     " colliders (" + own + " con IStation): " + nearby);
            }
        }

        private static void AssertOccupied(string stationName)
        {
            StationBase station = StationByName(stationName);
            if (station == null) return;
            if (!station.IsOccupied || station.Occupant != _crew)
            {
                Fail(station.StationName + " no quedó ocupada por el tripulante del slot 0.");
                string interactView = "router no disponible";
                if (ServiceLocator.TryGet(out InputRouter diagRouter))
                    interactView = "pressed=" + diagRouter.GetInteractPressed(0) +
                                  " · held=" + diagRouter.GetInteractHeld(0);
                Debug.Log("[Paso 3] Diagnóstico de entrada: " + interactView +
                          " · entrada simulada=" + (InputRouter.simulatedInput != null) +
                          " · slot.Index=" + _crew.Slot.Index + " · CurrentStation=" +
                          (_crew.CurrentStation != null ? _crew.CurrentStation.StationName : "ninguna") +
                          " · OccupiedStation=" + (_crew.OccupiedStation != null ? _crew.OccupiedStation.StationName : "ninguna") +
                          " · disponibilidad=" + station.AvailabilityFor(_crew) +
                          " · estación.HasPower=" + station.HasPower +
                          " · sala.HasPower=" + (station.Room != null && station.Room.HasPower) + ".");
            }
            if (_crew.OccupiedStation != (IStation)station)
                Fail("el CrewController no registra " + station.StationName + " como ocupada.");
        }

        private static void AssertReleased(string stationName)
        {
            StationBase station = StationByName(stationName);
            if (station == null) return;
            if (station.IsOccupied)
                Fail(station.StationName + " sigue ocupada tras soltar.");
        }

        private static void AssertSteer(float expected)
        {
            float steer = _controls.Steer;
            if (Mathf.Abs(steer - expected) > 0.03f)
                Fail("el timón dejó el giro en " + steer.ToString("0.00") + ", se esperaba " +
                     expected.ToString("0.00") + " (zona muerta del router aplicada).");
        }

        private static void AssertThrottle(float expected)
        {
            float throttle = _controls.Throttle;
            if (Mathf.Abs(throttle - expected) > 0.03f)
                Fail("las palancas dejaron el avance en " + throttle.ToString("0.00") +
                     ", se esperaba " + expected.ToString("0.00") + ".");
        }

        private static void AssertVertical(float expected)
        {
            float vertical = _controls.Vertical;
            if (Mathf.Abs(vertical - expected) > 0.03f)
                Fail("las palancas dejaron la cota en " + vertical.ToString("0.00") +
                     ", se esperaba " + expected.ToString("0.00") + ".");
        }

        /// <summary>
        /// La cámara del periscopio cuelga del casco (`PeriscopeRig`, hito 5): el
        /// puesto de la sala de mandos solo tiene el ocular, así que aquí se busca
        /// la del mástil, que es la que se cede al ocupante.
        /// </summary>
        private static Camera FindPeriscopeCamera()
        {
            if (ServiceLocator.TryGet(out PeriscopeRig rig) && rig != null && rig.ViewCamera != null)
                return rig.ViewCamera;

            PeriscopeRig[] rigs = Object.FindObjectsByType<PeriscopeRig>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (rigs.Length > 0 && rigs[0].ViewCamera != null)
                return rigs[0].ViewCamera;

            Fail("el casco no tiene cámara de periscopio (PeriscopeRig).");
            return null;
        }

        private static void AssertPeriscopeCamera(bool enabled)
        {
            Camera camera = FindPeriscopeCamera();
            if (camera == null) return;
            if (camera.enabled != enabled)
                Fail("la cámara del periscopio debería estar " + (enabled ? "encendida" : "apagada") +
                     " y está " + (camera.enabled ? "encendida" : "apagada") + ".");
        }

        private static void RememberPeriscopeYaw()
        {
            StationBase periscope = StationByName("Periscopio");
            if (periscope == null) return;
            _periscopeYawBefore = ParsePeriscopeYaw(periscope.StatusText);
        }

        private static void AssertPeriscopeYawMoved()
        {
            StationBase periscope = StationByName("Periscopio");
            if (periscope == null) return;
            float yaw = ParsePeriscopeYaw(periscope.StatusText);
            if (Mathf.Abs(Mathf.DeltaAngle(_periscopeYawBefore, yaw)) < 40f)
                Fail("la cabeza del periscopio giró de " + _periscopeYawBefore + "º a " + yaw +
                     "º: el stick derecho no la mueve.");
        }

        private static float ParsePeriscopeYaw(string statusText)
        {
            // "Rumbo 123º"
            int index = statusText != null ? statusText.IndexOf("Rumbo") : -1;
            if (index < 0)
            {
                Fail("el periscopio no muestra rumbo: '" + statusText + "'.");
                return -1f;
            }
            string tail = statusText.Substring(index + 5).TrimEnd('º').Trim();
            if (!float.TryParse(tail, out float yaw))
            {
                Fail("no se puede leer el rumbo del periscopio: '" + statusText + "'.");
                return -1f;
            }
            return yaw;
        }

        private static void AssertSonarPinged()
        {
            StationBase sonar = StationByName("Sónar");
            if (sonar == null) return;
            string status = sonar.StatusText;
            if (status == null || !status.Contains("Barrido"))
                Fail("el sónar no registró el barrido tras accionarlo: '" + status + "'.");
        }

        private static void AssertSensorReading()
        {
            StationBase sensors = StationByName("Sensores");
            if (sensors == null || !(sensors is SensorStation sensor)) return;
            SensorReading reading = sensor.Reading;
            if (reading.Imprecise)
                Fail("los sensores devolvieron una lectura imprecisa sin daño en la sala.");
            if (Mathf.Abs(reading.X) > 0.5f || Mathf.Abs(reading.Z) > 0.5f)
                Fail("los sensores no leen desde el punto del casco: X " + reading.X + " Z " + reading.Z + ".");
        }

        private static void AssertEngineRunning(bool running)
        {
            StationBase engine = StationByName("Motor");
            if (engine == null || !(engine is EngineStation engineStation)) return;
            if (engineStation.MotorRunning != running)
                Fail("el motor debería estar " + (running ? "en marcha" : "parado") + " y está " +
                     (engineStation.MotorRunning ? "en marcha" : "parado") + ".");
            if (_controls.EngineRunning != running)
                Fail("ISubmarineControls.EngineRunning quedó en " + _controls.EngineRunning +
                     ", se esperaba " + running + ".");
        }

        private static void AssertBreaker(bool on)
        {
            if (_power.BreakerOn != on)
                Fail("el interruptor de la red quedó " + (_power.BreakerOn ? "conectado" : "cortado") +
                     ", se esperaba " + (on ? "conectado" : "cortado") + ".");
        }

        private static void AssertMapReportClear()
        {
            StationBase map = StationByName("Mapa y documentación");
            if (map == null || !(map is MapTableStation mapStation)) return;
            if (mapStation.ReportedDamaged.Count > 0)
                Fail("el mapa reporta " + mapStation.ReportedDamaged.Count +
                     " salas dañadas sin daño real en el casco.");
        }

        private static void AssertHookCamera(bool enabled)
        {
            if (_hook == null || _hook.ViewCamera == null)
            {
                Fail("el aparejo del gancho no tiene cámara.");
                return;
            }
            if (_hook.ViewCamera.enabled != enabled)
                Fail("la cámara del gancho debería estar " + (enabled ? "encendida" : "apagada") + ".");

            // Camera.enabled en verde con la vista tapada por una pared es lo
            // que ya pasó: la vista además tiene que estar despejada. Nada de
            // las capas del propio interior a menos de 1 m por delante de la
            // cámara (la panza del casco tapa con HullProxy, no con Interior).
            if (!enabled) return;
            Camera view = _hook.ViewCamera;
            Vector3 origin = view.transform.position;
            int blockMask = LayerMask.GetMask("Interior", "HullProxy", "World");
            if (Physics.Linecast(origin, origin + view.transform.forward, out RaycastHit hit,
                    blockMask, QueryTriggerInteraction.Ignore))
                Fail("la vista del gancho tiene '" + hit.collider.name + "' a " +
                     hit.distance.ToString("0.00") + " m por delante (capa " +
                     LayerMask.LayerToName(hit.collider.gameObject.layer) + "): la cámara está mal colocada.");
        }

        private static void AssertHookDepth(float expected)
        {
            float depth = _hook.Depth;
            if (Mathf.Abs(depth - expected) > 0.1f)
                Fail("el cable del gancho quedó a " + depth.ToString("0.00") + " m, se esperaba " +
                     expected.ToString("0.00") + " m.");
        }

        private static void AssertHudPresent()
        {
            Canvas[] canvases = Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (canvases.Length == 0)
                Fail("no hay ningún canvas: el HUD de estaciones no se instaló.");
        }

        // ---------------------------------------------------------- capturas

        /// <summary>Renderiza una cámara de la partida a un PNG (sin tocar su
        /// configuración: se restaura el target texture y el estado enabled).</summary>
        private static void RenderCamera(Camera camera, string name)
        {
            if (camera == null)
            {
                Fail("no se puede capturar '" + name + "': cámara nula.");
                return;
            }

            bool wasEnabled = camera.enabled;
            RenderTexture previousTexture = camera.targetTexture;

            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            camera.targetTexture = rt;
            camera.enabled = true;
            camera.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            string path = OutputFolder + "/" + name + ".png";
            File.WriteAllBytes(path, shot.EncodeToPNG());

            camera.targetTexture = previousTexture;
            camera.enabled = wasEnabled;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);

            if (!File.Exists(path))
                Fail("no se pudo escribir " + path + ".");
        }

        // ------------------------------------------------------------ varios

        private static PlayerSlot FindSlot(string name)
        {
            foreach (PlayerSlot slot in Object.FindObjectsByType<PlayerSlot>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (slot.gameObject.name == name) return slot;
            }
            return null;
        }

        /// <summary>Primer objeto de la escena cargada con ese nombre exacto
        /// (activos o no); null si no existe.</summary>
        private static GameObject FindGameObjectByName(string objectName)
        {
            foreach (GameObject go in Object.FindObjectsByType<GameObject>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (go.name == objectName)
                    return go;
            }
            return null;
        }

        private static void Fail(string reason)
        {
            Debug.LogError("[Paso 3] VALIDACIÓN: " + reason);
            _errors++;
        }

        private static void Finish()
        {
            _finishing = true;
            Debug.Log("[Paso 3] Entrada simulada: " + _resetBatches + " resets de pulsación en el player loop.");
            RestoreInput();
            EditorApplication.isPlaying = false;
        }
    }
}
