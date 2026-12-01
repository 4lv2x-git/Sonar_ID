using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Stations;
using SonarCrew.Submarine;
using SonarCrew.UI;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Validación del hito 6b (persona B) sin mando ni playtest manual: entra
    /// en PLAY sobre `Bootstrap`, espera al interior aditivo y comprueba,
    /// contra los objetos reales del HUD, lo que pide el hito:
    /// tipografía grande en el HUD de cada jugador, banner de ocupación que
    /// aparece al tomar una estación y se retira al soltarla, vista de águila
    /// del panel de integridad, pantalla de sónar viva (el evento de contactos
    /// de A llega) y el audio procedural cargado en el HudAudio.
    /// No guarda escenas ni assets: solo lee y llama a la API pública.
    /// Deja el resultado en el log y sale con código 1 si algo falla.
    ///
    /// Entrada por lotes (SIN -quit: el ciclo de play lo cierra todo):
    /// -executeMethod SonarCrew.EditorTools.Hito6bValidation.RunBatchPlay
    /// </summary>
    public static class Hito6bValidation
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";

        private const float InteriorTimeout = 60f;

        /// <summary>Tiempo de escucha del sónar: el ping va cada 1.5 s.</summary>
        private const float SonarListenSeconds = 4.5f;

        private static int _checks;
        private static int _failures;
        private static int _phase;
        private static float _startTime;
        private static float _phaseStart;
        private static bool _finished;
        private static bool _slotForced;

        private static int _sonarEvents;
        private static StationBase _station;
        private static CrewController _crew;
        private static MapTableStation _mapStation;

        [MenuItem("SonarCrew/Hito 6b (persona B)/Validar HUD y gamefeel", false, 61)]
        public static void RunBatchPlay()
        {
            _checks = 0;
            _failures = 0;
            _phase = 0;
            _finished = false;
            _sonarEvents = 0;
            _station = null;
            _crew = null;

            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Tick;
            _startTime = Time.realtimeSinceStartup;
            _phaseStart = Time.realtimeSinceStartup;

            GameEvents.SonarContactsUpdated += OnSonarContacts;

            Debug.Log("[Hito 6b] Validación: entrando en PLAY.");
            EditorApplication.isPlaying = true;
        }

        private static void OnSonarContacts(IReadOnlyList<SonarContact> contacts)
        {
            _sonarEvents++;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode || !_finished) return;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.update -= Tick;
            GameEvents.SonarContactsUpdated -= OnSonarContacts;

            int code = _failures > 0 ? 1 : 0;
            Debug.Log("[Hito 6b] Validación terminada: " + (_checks - _failures) + "/" + _checks +
                      " comprobaciones OK, " + _failures + " fallos.");
            EditorApplication.Exit(code);
        }

        private static void Tick()
        {
            if (_finished || !EditorApplication.isPlaying || EditorApplication.isPaused) return;

            switch (_phase)
            {
                case 0:
                    if (!HudReady())
                    {
                        // Sin mandos conectados, todos los slots arrancan apagados
                        // y el HUD se construye al activarse: forzamos el primer
                        // slot como haría un mando real y seguimos esperando.
                        if (!_slotForced)
                        {
                            PlayerSlot[] slots = Object.FindObjectsByType<PlayerSlot>(
                                FindObjectsInactive.Include);
                            if (slots.Length > 0)
                            {
                                slots[0].SetActive(true);
                                _slotForced = true;
                                Debug.Log("[Hito 6b] Slot " + slots[0].Index +
                                          " forzado sin mando para validar el HUD.");
                            }
                        }

                        if (Time.realtimeSinceStartup - _startTime > InteriorTimeout)
                        {
                            Fail("el HUD del hito 6b no apareció en " + InteriorTimeout + " s");
                            Finish();
                        }
                        return;
                    }

                    RunHudChecks();
                    RunAudioChecks();
                    RunSonarWiringChecks();
                    OccupyStation();
                    _phase = 1;
                    _phaseStart = Time.realtimeSinceStartup;
                    return;

                case 1:
                    // Deja pasar unos pings del sónar y un rato de banner visible.
                    if (Time.realtimeSinceStartup - _phaseStart < SonarListenSeconds) return;

                    RunBannerOccupiedChecks();
                    Check(_sonarEvents > 0, "el SonarSystem emite contactos y el HUD puede consumirlos (" +
                          _sonarEvents + " eventos en " + SonarListenSeconds + " s)");
                    RunScopeVisibleChecks(true);
                    ReleaseStation();
                    _phase = 2;
                    return;

                case 2:
                    RunBannerReleasedChecks();
                    RunScopeVisibleChecks(false);
                    OccupyMapStation();
                    _phase = 3;
                    return;

                case 3:
                    RunEagleVisibleChecks(true);
                    if (_mapStation != null) _mapStation.Release(_crew);
                    _phase = 4;
                    return;

                case 4:
                    RunEagleVisibleChecks(false);
                    Finish();
                    return;
            }
        }

        // ------------------------------------------------------------ fases

        private static bool HudReady()
        {
            return FindFirst<StationHUD>() != null
                   && FindFirst<IntegrityHUD>() != null
                   && FindFirst<VictoryHUD>() != null
                   && FindFirst<HudAudio>() != null;
        }

        private static void RunHudChecks()
        {
            StationHUD[] huds = Object.FindObjectsByType<StationHUD>(FindObjectsInactive.Include);

            Check(huds.Length >= 1, "hay HUD de estación instalado (" + huds.Length + ")");
            Check(Object.FindObjectsByType<StationHudInstaller>(FindObjectsInactive.Include).Length == 1,
                "hay un único instalador de HUD");

            // El HUD se construye al activarse el slot: los slots apagados aún no
            // tienen canvas. Cada HUD construido debe tener banner y pantalla.
            int built = 0;
            foreach (StationHUD hud in huds)
            {
                SerializedObject serialized = new SerializedObject(hud);
                SerializedProperty fontSize = serialized.FindProperty("baseFontSize");
                Check(fontSize != null && fontSize.intValue >= 24,
                    "la tipografía base es grande (" +
                    (fontSize != null ? fontSize.intValue.ToString() : "?") + " pt)");

                if (hud.transform.childCount == 0) continue;
                built++;

                Check(HasChild(hud, "BannerOcupacion"), "el HUD construido tiene banner de ocupación");
                Check(HasChild(hud, "Sonar"), "el HUD construido tiene pantalla de sónar");
            }

            Check(built >= 1, "al menos un HUD está construido (slots activos: " + built + ")");

            // La pantalla del sónar está cerrada por defecto: se abre al ocupar
            // su estación, y su etiqueta también.
            foreach (StationHUD hud in huds)
            {
                if (hud.transform.childCount == 0) continue;
                GameObject scope = FindDescendant(hud, "Sonar");
                Check(scope != null && !scope.activeInHierarchy,
                    "la pantalla del sónar está oculta por defecto");
                GameObject label = FindDescendant(hud, "EtiquetaSonar");
                Check(label != null && !label.activeInHierarchy,
                    "la etiqueta del sónar está oculta por defecto");
            }

            IntegrityHUD integrity = FindFirst<IntegrityHUD>();

            // La vista de águila también está cerrada: se consulta en la mesa
            // de la sala de información.
            GameObject eagle = FindDescendant(integrity, "VistaAguila");
            Check(eagle != null && !eagle.activeInHierarchy,
                "la vista de águila está oculta por defecto (se abre con la mesa de información)");

            // Fila inferior: barra de agua donde estaba el contador de chapas,
            // contador a su lado y aviso de estaciones por encima.
            GameObject bar = FindDescendant(integrity, "BarraAgua");
            Check(bar != null && Mathf.Abs(bar.GetComponent<RectTransform>().anchoredPosition.y - 48f) < 2f,
                "la barra de agua está en la fila inferior (y=48)");
            GameObject plates = FindDescendant(integrity, "TextoChapas");
            Check(plates != null &&
                  Mathf.Abs(plates.GetComponent<RectTransform>().anchoredPosition.x - 480f) < 2f &&
                  Mathf.Abs(plates.GetComponent<RectTransform>().anchoredPosition.y - 48f) < 2f,
                "el contador de chapas queda al lado de la barra de agua (x=480)");

            foreach (StationHUD hud in huds)
            {
                if (hud.transform.childCount == 0) continue;
                GameObject prompt = FindDescendant(hud, "Aviso");
                Check(prompt != null && prompt.GetComponent<RectTransform>().anchoredPosition.y >= 100f,
                    "el aviso de estación queda por encima de la barra de agua (y=110)");
            }

            Check(HasChild(integrity, "VistaAguila"), "el panel de integridad tiene vista de águila");
            Check(HasChild(integrity, "SalaMANDOS"), "la vista de águila marca la sala de mandos");
            Check(HasChild(integrity, "SalaMÁQUINAS"), "la vista de águila marca la sala de máquinas");
            Check(HasChild(integrity, "SalaGANCHO"), "la vista de águila marca la sala del gancho");
            Check(HasChild(integrity, "BarraAgua"), "el panel de integridad tiene barra de agua");
            Check(HasChild(FindFirst<VictoryHUD>(), "Titulo"), "la pantalla de resultado tiene título");
        }

        private static void RunAudioChecks()
        {
            HudAudio audio = FindFirst<HudAudio>();
            Check(audio != null, "hay un HudAudio global");
            Check(audio != null && audio.GetComponent<AudioSource>() != null, "el HudAudio tiene AudioSource");

            string[] clips =
            {
                "sfx_ocupar", "sfx_soltar", "sfx_alarma", "sfx_ping", "sfx_impacto",
                "sfx_fuga", "sfx_reparar", "sfx_victoria", "sfx_derrota"
            };

            foreach (string clip in clips)
            {
                Check(Resources.Load<AudioClip>("Audio/" + clip) != null,
                    "el clip de audio existe: " + clip);
            }
        }

        private static void RunSonarWiringChecks()
        {
            SonarSystem sonar = FindFirst<SonarSystem>();
            Check(sonar != null, "el casco tiene SonarSystem del hito 3");

            if (sonar != null)
            {
                SerializedObject serialized = new SerializedObject(sonar);
                Check(serialized.FindProperty("config").objectReferenceValue != null,
                    "el SonarSystem tiene su SonarConfig enlazado");
                Check(FindFirst<NavigationSystem>() != null, "el casco tiene NavigationSystem");
            }
        }

        private static void OccupyStation()
        {
            _station = FindFirst<SonarStation>();
            _crew = FindFirst<CrewController>();

            if (_station == null || _crew == null)
            {
                Fail("no hay estación o tripulante para probar el banner");
                return;
            }

            // La liberación por distancia es regla del juego (releaseRadius 3.2 m):
            // el tripulante de verdad se coloca junto a la estación antes de ocuparla.
            Vector3 stationPosition = _station.StationTransform.position;
            _crew.transform.position = new Vector3(stationPosition.x + 1.2f,
                _crew.transform.position.y, stationPosition.z);

            bool occupied = _station.TryOccupy(_crew);
            Check(occupied, "el tripulante ocupa la estación (" + _station.StationName + ")");

            if (!occupied)
            {
                _station = null;
                _crew = null;
            }
        }

        private static void RunBannerOccupiedChecks()
        {
            if (_station == null) return;

            GameObject banner = GameObject.Find("BannerOcupacion");
            Check(banner != null && banner.activeInHierarchy,
                "el banner de ocupación se ve al ocupar la estación");

            StationHUD hud = HudOf(_crew);
            Check(hud != null && HasText(hud, _station.StationName),
                "el banner nombra la estación ocupada");
        }

        private static void ReleaseStation()
        {
            if (_station == null) return;
            _station.Release(_crew);
        }

        private static void RunBannerReleasedChecks()
        {
            if (_station == null) return;

            GameObject banner = GameObject.Find("BannerOcupacion");
            Check(banner == null || !banner.activeInHierarchy,
                "el banner se retira al soltar la estación");

            StationHUD hud = HudOf(_crew);
            Check(hud != null && HasChild(hud, "AvisoSoltar"),
                "hay un aviso breve al soltar la estación");
        }

        /// <summary>La pantalla del sónar solo se abre con su estación ocupada.</summary>
        private static void RunScopeVisibleChecks(bool expected)
        {
            StationHUD hud = HudOf(_crew);
            if (hud == null)
            {
                Check(false, "el HUD del tripulante existe para revisar el sónar");
                return;
            }

            GameObject scope = FindDescendant(hud, "Sonar");
            Check(scope != null && scope.activeInHierarchy == expected,
                expected
                    ? "la pantalla del sónar se abre al ocupar la estación de sónar"
                    : "la pantalla del sónar se cierra al soltar la estación de sónar");
        }

        /// <summary>Ocupa la mesa de la sala de información, que abre la vista de águila.</summary>
        private static void OccupyMapStation()
        {
            _mapStation = FindFirst<MapTableStation>();
            if (_mapStation == null || _crew == null)
            {
                Check(false, "hay mesa de información y tripulante para probar la vista de águila");
                return;
            }

            Vector3 stationPosition = _mapStation.StationTransform.position;
            _crew.transform.position = new Vector3(stationPosition.x + 1.2f,
                _crew.transform.position.y, stationPosition.z);

            Check(_mapStation.TryOccupy(_crew),
                "el tripulante ocupa la mesa de información (" + _mapStation.StationName + ")");
        }

        /// <summary>La vista de águila solo se ve con la mesa de información ocupada.</summary>
        private static void RunEagleVisibleChecks(bool expected)
        {
            if (_mapStation == null) return;

            GameObject eagle = FindDescendant(FindFirst<IntegrityHUD>(), "VistaAguila");
            Check(eagle != null && eagle.activeInHierarchy == expected,
                expected
                    ? "la vista de águila se abre al ocupar la mesa de información"
                    : "la vista de águila se cierra al soltar la mesa de información");
        }

        // ------------------------------------------------------------ helpers

        private static StationHUD HudOf(CrewController crew)
        {
            if (crew == null || crew.CrewCamera == null) return null;

            return crew.CrewCamera.GetComponent<StationHUD>();
        }

        /// <summary>Busca un descendiente por nombre, activo o no.</summary>
        private static bool HasChild(Component root, string childName)
        {
            return FindDescendant(root, childName) != null;
        }

        /// <summary>Devuelve el descendiente por nombre, activo o no, o null.</summary>
        private static GameObject FindDescendant(Component root, string childName)
        {
            if (root == null) return null;

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == childName) return child.gameObject;
            }
            return null;
        }

        private static bool HasText(Component root, string content)
        {
            if (root == null) return false;

            string wanted = content.ToUpper();
            foreach (UnityEngine.UI.Text text in root.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                if (text.text.ToUpper().Contains(wanted)) return true;
            }
            return false;
        }

        private static T FindFirst<T>() where T : Object
        {
            T[] found = Object.FindObjectsByType<T>(FindObjectsInactive.Exclude);
            return found.Length > 0 ? found[0] : null;
        }

        private static void Check(bool condition, string description)
        {
            _checks++;
            if (condition)
            {
                Debug.Log("[Hito 6b] OK: " + description);
            }
            else
            {
                Debug.LogError("[Hito 6b] FALLO: " + description);
                _failures++;
            }
        }

        private static void Fail(string description)
        {
            Check(false, description);
        }

        private static void Finish()
        {
            _finished = true;
            EditorApplication.isPlaying = false;
        }
    }
}
