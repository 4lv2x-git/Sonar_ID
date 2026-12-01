using UnityEngine;
using UnityEngine.UI;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.UI
{
    /// <summary>
    /// HUD de estación por jugador (hitos 2 y 6b): retícula, aviso de estación
    /// cercana con su motivo de bloqueo, estado de la estación, aviso de falta de
    /// energía y alarmas, todo con la tipografía grande y los paneles de
    /// <see cref="HudStyle"/>. Hito 6b: banner grande al ocupar una estación con
    /// el color del jugador (queda visible mientras se opera, con animación de
    /// entrada y aviso breve al soltar) y pantalla de sónar con los blips del
    /// evento de contactos de A, visible solo mientras se ocupa la estación de
    /// sónar. Se construye en tiempo de ejecución para no depender de prefabs;
    /// el grupo se ancla al rect de la cámara del slot para respetar la pantalla
    /// dividida.
    /// </summary>
    public class StationHUD : MonoBehaviour
    {
        [SerializeField] private CrewController crew;
        [SerializeField] private Camera hudCamera;
        [SerializeField] private int baseFontSize = 26;

        [Header("Glifos (dependen del mando; en Xbox: Y = interactuar, X = accionar)")]
        [SerializeField] private string interactGlyph = "Y";

        [Header("Sónar (hito 6b)")]
        [Tooltip("Alcance que representa el borde de la pantalla del sónar. Debe cuadrar con el range del SonarConfig de A (120 por defecto).")]
        [SerializeField] private float sonarScopeRange = 120f;

        private const float AlarmDuration = 4f;

        /// <summary>Los textos se refrescan a 10 Hz: no hace falta más y evita reconstrucciones por frame.</summary>
        private const float RefreshInterval = 0.1f;

        /// <summary>Un ping ausente más de este tiempo apaga la pantalla del sónar.</summary>
        private const float SonarStaleSeconds = 3.5f;

        private const int MaxBlips = 64;

        /// <summary>Tamaño de diseño del HUD: coincide con la resolución de referencia del canvas.</summary>
        private static readonly Vector2 DesignSize = new Vector2(1920f, 1080f);

        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _group;
        private RectTransform _root;
        private Text _promptText;
        private Image _promptPanel;
        private Image _promptAccent;
        private Text _statusTitleText;
        private Text _statusDetailText;
        private Image _statusPanel;
        private Image _statusAccent;
        private Text _powerText;
        private Image _powerPanel;
        private Image _powerAccent;
        private Text _alarmText;
        private Image _alarmPanel;
        private Image _alarmAccent;
        private Color _alarmBase = HudStyle.Alarm;
        private float _alarmUntil;
        private float _refreshTimer;
        private Rect _lastRect = new Rect(-1f, -1f, -1f, -1f);
        private Vector2 _lastScreenSize = new Vector2(-1f, -1f);

        // Banner de ocupación (hito 6b).
        private RectTransform _bannerRect;
        private GameObject _banner;
        private Image _bannerAccentTop;
        private Image _bannerAccentBottom;
        private Image _bannerIcon;
        private Text _bannerTitle;
        private Text _bannerHint;
        private float _bannerTime = -1f;
        private Text _releaseText;
        private float _releaseUntil;

        // Pantalla de sónar (hito 6b): solo se abre al ocupar la estación.
        private Image _scope;
        private Image _scopeStatusPanel;
        private Text _scopeStatusText;
        private Text _scopeLabel;
        private bool _scopeVisible;
        private readonly Image[] _blips = new Image[MaxBlips];
        private SonarContact[] _contacts;
        private float _lastContactsTime = -999f;

        private int SlotIndex => crew != null && crew.Slot != null ? crew.Slot.Index : 0;

        private void Awake()
        {
            if (crew == null) crew = GetComponentInParent<CrewController>();
            if (hudCamera == null) hudCamera = GetComponent<Camera>();
            Build();
        }

        private void OnEnable()
        {
            GameEvents.AlarmRaised += OnAlarmRaised;
            GameEvents.HullImpacted += OnHullImpacted;
            GameEvents.StationOccupied += OnStationOccupied;
            GameEvents.StationReleased += OnStationReleased;
            GameEvents.SonarContactsUpdated += OnSonarContactsUpdated;
        }

        private void OnDisable()
        {
            GameEvents.AlarmRaised -= OnAlarmRaised;
            GameEvents.HullImpacted -= OnHullImpacted;
            GameEvents.StationOccupied -= OnStationOccupied;
            GameEvents.StationReleased -= OnStationReleased;
            GameEvents.SonarContactsUpdated -= OnSonarContactsUpdated;
        }

        private void Update()
        {
            if (_root == null) return;

            FollowCameraRect();
            UpdateAlarm();
            UpdateAlarmPulse();
            UpdateBanner(Time.unscaledDeltaTime);
            UpdateReleaseFlash();
            UpdateScopeVisibility();

            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer > 0f) return;
            _refreshTimer = RefreshInterval;

            UpdatePrompt();
            UpdateStatus();
            UpdatePower();
            UpdateScopeStatus();
        }

        // -------------------------------------------------------------- montaje

        private void Build()
        {
            _canvas = HudStyle.CreateCanvas("HUD_J" + (SlotIndex + 1), transform, 10 + SlotIndex);
            _scaler = _canvas.GetComponent<CanvasScaler>();

            GameObject groupObject = new GameObject("Grupo", typeof(RectTransform));
            _group = groupObject.GetComponent<RectTransform>();
            _group.SetParent(_canvas.transform, false);

            // El HUD se diseña a 1920x1080 y se escala completo para caber en el
            // rect de la cámara del slot. La escala se ajusta en el CanvasScaler
            // (texto rasterizado a su tamaño final: nítido), nunca con un
            // localScale, que dibuja los glifos a diseño y los reduce (borroso).
            GameObject viewObject = new GameObject("Vista", typeof(RectTransform));
            _root = viewObject.GetComponent<RectTransform>();
            _root.SetParent(_group, false);
            _root.anchorMin = new Vector2(0.5f, 0.5f);
            _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.anchoredPosition = Vector2.zero;
            _root.sizeDelta = DesignSize;

            BuildCrosshair();
            BuildStatusPanel();
            BuildPowerPanel();
            BuildAlarmPanel();
            BuildBanner();
            BuildPromptPanel();
            BuildSonarScope();
        }

        private void BuildCrosshair()
        {
            GameObject crosshairObject = new GameObject("Reticula", typeof(RectTransform), typeof(Image));
            RectTransform crosshairRect = crosshairObject.GetComponent<RectTransform>();
            crosshairRect.SetParent(_root, false);
            HudStyle.Anchor(crosshairRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(7f, 7f));

            Image crosshair = crosshairObject.GetComponent<Image>();
            crosshair.color = new Color(1f, 1f, 1f, 0.7f);
            crosshair.raycastTarget = false;
        }

        private void BuildStatusPanel()
        {
            _statusPanel = HudStyle.CreatePanel(_root, "Estado", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(20f, -20f), new Vector2(560f, 118f),
                HudStyle.PanelDark, HudStyle.PlayerColor(SlotIndex), 4f);

            _statusTitleText = HudStyle.CreateText(_statusPanel.transform, "Titulo", baseFontSize + 6,
                HudStyle.PlayerColor(SlotIndex), TextAnchor.UpperLeft, FontStyle.Bold);
            HudStyle.Anchor(_statusTitleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 1f), new Vector2(18f, -14f), new Vector2(524f, 44f));

            _statusDetailText = HudStyle.CreateText(_statusPanel.transform, "Detalle", baseFontSize - 4,
                HudStyle.TextSoft, TextAnchor.UpperLeft, FontStyle.Normal);
            HudStyle.Anchor(_statusDetailText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 1f), new Vector2(18f, -62f), new Vector2(524f, 48f));

            _statusTitleText.text = "J" + (SlotIndex + 1);
            _statusDetailText.text = string.Empty;

            _statusAccent = _statusPanel.transform.Find("AcentoArriba")?.GetComponent<Image>();
        }

        private void BuildPowerPanel()
        {
            _powerPanel = HudStyle.CreatePanel(_root, "Energia", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(470f, 62f),
                HudStyle.PanelAmber, HudStyle.Warn, 4f);

            _powerText = HudStyle.CreateText(_powerPanel.transform, "Texto", baseFontSize + 2,
                HudStyle.Warn, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_powerText.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            _powerText.text = string.Empty;
            _powerAccent = _powerPanel.transform.Find("AcentoArriba")?.GetComponent<Image>();
        }

        private void BuildAlarmPanel()
        {
            _alarmPanel = HudStyle.CreatePanel(_root, "Alarma", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(420f, 66f),
                HudStyle.PanelRed, HudStyle.Alarm, 5f);

            _alarmText = HudStyle.CreateText(_alarmPanel.transform, "Texto", baseFontSize + 12,
                HudStyle.Alarm, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_alarmText.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            _alarmText.text = string.Empty;
            _alarmPanel.gameObject.SetActive(false);
            _alarmAccent = _alarmPanel.transform.Find("AcentoArriba")?.GetComponent<Image>();
        }

        private void BuildBanner()
        {
            // Banner de ocupación: la confirmación grande de que esta tripulante
            // maneja la estación. Queda visible mientras se opera.
            Image bannerPanel = HudStyle.CreatePanel(_root, "BannerOcupacion", new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -108f), new Vector2(880f, 148f),
                HudStyle.PanelDark, HudStyle.PlayerColor(SlotIndex), 6f);
            _banner = bannerPanel.gameObject;
            _bannerRect = bannerPanel.rectTransform;

            _bannerAccentTop = _banner.transform.Find("AcentoArriba")?.GetComponent<Image>();
            _bannerAccentBottom = _banner.transform.Find("AcentoAbajo")?.GetComponent<Image>();

            _bannerIcon = HudStyle.CreateCircle(bannerPanel.transform, "Icono", new Vector2(0f, 0.5f),
                new Vector2(36f, 0f), new Vector2(26f, 26f), HudStyle.PlayerColor(SlotIndex));

            _bannerTitle = HudStyle.CreateText(bannerPanel.transform, "Titulo", baseFontSize + 18,
                Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            HudStyle.Anchor(_bannerTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 1f), new Vector2(72f, -16f), new Vector2(780f, 74f));

            _bannerHint = HudStyle.CreateText(bannerPanel.transform, "Ayuda", baseFontSize,
                HudStyle.TextSoft, TextAnchor.MiddleLeft, FontStyle.Normal);
            HudStyle.Anchor(_bannerHint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 0f), new Vector2(72f, 12f), new Vector2(780f, 40f));

            _banner.SetActive(false);

            _releaseText = HudStyle.CreateText(_root, "AvisoSoltar", baseFontSize + 4,
                HudStyle.TextSoft, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_releaseText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -108f), new Vector2(880f, 54f));
            _releaseText.text = string.Empty;
        }

        private void BuildPromptPanel()
        {
            // Encima de la fila inferior compartida (barra de agua y chapas del
            // IntegrityHUD): en pantalla partida coincide con la parte baja de
            // los viewport y no debe taparlos.
            _promptPanel = HudStyle.CreatePanel(_root, "Aviso", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(900f, 64f),
                HudStyle.PanelDark, new Color(0.2f, 0.55f, 0.75f, 0.9f), 4f);
            _promptAccent = _promptPanel.transform.Find("AcentoArriba")?.GetComponent<Image>();

            _promptText = HudStyle.CreateText(_promptPanel.transform, "Texto", baseFontSize + 4,
                Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_promptText.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            _promptText.text = string.Empty;
            _promptPanel.gameObject.SetActive(false);
        }

        private void BuildSonarScope()
        {
            // Pantalla del sónar (hito 6b): círculo con los blips del último
            // barrido de A, terreno en cian y hazards en rojo, proa arriba.
            // Solo se ve mientras este tripulante ocupa la estación de sónar:
            // es el monitor de esa sala, no un instrumento de a bordo.
            _scope = HudStyle.CreateCircle(_root, "Sonar", new Vector2(1f, 0f),
                new Vector2(-186f, 186f), new Vector2(296f, 296f), new Color(0.02f, 0.08f, 0.12f, 0.82f));
            RectTransform scopeRect = _scope.rectTransform;

            // Anillo exterior y cruz de proa: dos círculos y dos líneas finas.
            HudStyle.CreateCircle(scopeRect, "Anillo", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(296f, 296f), new Color(0.3f, 0.85f, 1f, 0.35f)).transform.SetAsFirstSibling();
            HudStyle.CreateCircle(scopeRect, "Centro", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(148f, 148f), new Color(0.02f, 0.08f, 0.12f, 0.95f));
            Image forwardLine = HudStyle.CreateSolid(scopeRect, "LineaProa",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Color(0.3f, 0.85f, 1f, 0.25f));
            forwardLine.rectTransform.offsetMin = new Vector2(-1f, 0f);
            forwardLine.rectTransform.offsetMax = new Vector2(1f, -16f);
            Image centerLine = HudStyle.CreateSolid(scopeRect, "LineaCentro",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.3f, 0.85f, 1f, 0.25f));
            centerLine.rectTransform.offsetMin = new Vector2(-1f, -14f);
            centerLine.rectTransform.offsetMax = new Vector2(1f, 14f);

            // El casco en el centro: la posición real del submarino.
            HudStyle.CreateCircle(scopeRect, "Casco", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(22f, 22f), Color.white);

            for (int i = 0; i < MaxBlips; i++)
            {
                Image blip = HudStyle.CreateCircle(scopeRect, "Blip" + i, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(16f, 16f), Color.cyan);
                blip.gameObject.SetActive(false);
                _blips[i] = blip;
            }

            _scopeStatusPanel = HudStyle.CreatePanel(scopeRect, "Estado", Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0f), Color.clear, 0f);
            _scopeStatusText = HudStyle.CreateText(scopeRect, "TextoEstado", baseFontSize,
                HudStyle.TextSoft, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_scopeStatusText.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _scopeStatusText.text = string.Empty;

            _scopeLabel = HudStyle.CreateText(_root, "EtiquetaSonar", baseFontSize - 4,
                HudStyle.TextSoft, TextAnchor.MiddleCenter, FontStyle.Normal);
            HudStyle.Anchor(_scopeLabel.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(0.5f, 1f), new Vector2(-186f, 326f), new Vector2(340f, 34f));
            _scopeLabel.text = "SÓNAR";

            // Cerrado por defecto: se abre al ocupar la estación de sónar.
            _scopeVisible = false;
            _scope.gameObject.SetActive(false);
            _scopeLabel.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ seguimiento

        private void FollowCameraRect()
        {
            Rect rect = hudCamera != null ? hudCamera.rect : new Rect(0f, 0f, 1f, 1f);
            Vector2 screen = new Vector2(Screen.width, Screen.height);
            if (rect == _lastRect && screen == _lastScreenSize) return;

            _lastRect = rect;
            _lastScreenSize = screen;

            // El grupo cubre exactamente el viewport de este jugador en unidades
            // de canvas (el canvas overlay es de pantalla completa).
            _group.anchorMin = rect.min;
            _group.anchorMax = rect.max;
            _group.offsetMin = Vector2.zero;
            _group.offsetMax = Vector2.zero;

            if (_scaler == null) return;

            // La escala se mete en el CanvasScaler: el texto se rasteriza a su
            // tamaño final en pantalla (nítido) en vez de dibujarse a 1920x1080
            // y reducirse después con un localScale (borroso).
            float fitX = Mathf.Max(rect.width, 0.01f) * screen.x / DesignSize.x;
            float fitY = Mathf.Max(rect.height, 0.01f) * screen.y / DesignSize.y;

            // El match elige el eje limitante (0 = ancho, 1 = alto), de modo que
            // el grupo mide exactamente el diseño en píxeles del viewport y la
            // vista queda a escala 1: en el otro eje solo letterboxea.
            _scaler.matchWidthOrHeight = fitX <= fitY ? 0f : 1f;
            _scaler.referenceResolution = new Vector2(screen.x / fitX, screen.y / fitY);
            _root.localScale = Vector3.one;
        }

        // ---------------------------------------------------------------- avisos

        private void UpdatePrompt()
        {
            if (crew == null || _promptText == null) return;

            // Operando una estación, el banner muestra la ayuda de mando:
            // el aviso inferior sobra.
            if (crew.OccupiedStation != null)
            {
                SetActive(_promptPanel, false);
                return;
            }

            // Fuga cercana (hito 5): el aviso de reparación manda sobre la estación,
            // porque es lo urgente y solo aparece dentro de una sala dañada.
            RepairPoint repair = crew.CurrentRepairPoint;
            if (repair != null && repair.NeedsRepair)
            {
                SetActive(_promptPanel, true);
                HudStyle.SetText(_promptText, repair.Repairing
                    ? repair.Prompt + " · " + Mathf.RoundToInt(repair.Progress01 * 100f) + "%"
                    : repair.Prompt);
                _promptText.color = HudStyle.Warn;
                if (_promptAccent != null) _promptAccent.color = HudStyle.Warn;
                return;
            }

            IStation focused = crew.CurrentStation;
            if (focused == null)
            {
                SetActive(_promptPanel, false);
                return;
            }

            StationAvailability availability = focused.AvailabilityFor(crew);
            SetActive(_promptPanel, true);
            if (availability == StationAvailability.Available)
            {
                HudStyle.SetText(_promptText, "[" + interactGlyph + "]  " + focused.StationName);
                _promptText.color = Color.white;
                if (_promptAccent != null) _promptAccent.color = new Color(0.2f, 0.55f, 0.75f, 0.9f);
            }
            else
            {
                HudStyle.SetText(_promptText, focused.StationName + " · " + Describe(availability));
                _promptText.color = new Color(1f, 0.65f, 0.55f);
                if (_promptAccent != null) _promptAccent.color = new Color(0.7f, 0.25f, 0.2f, 0.9f);
            }
        }

        private void UpdateStatus()
        {
            if (crew == null || _statusTitleText == null) return;

            string label = "J" + (SlotIndex + 1);
            Color accent = HudStyle.PlayerColor(SlotIndex);

            IStation operating = crew.OccupiedStation;
            IStation near = crew.CurrentStation;

            if (operating != null)
            {
                HudStyle.SetText(_statusTitleText, label + "  ·  " + operating.StationName.ToUpper());
                HudStyle.SetText(_statusDetailText, operating.StatusText);
            }
            else if (near != null)
            {
                HudStyle.SetText(_statusTitleText, label + "  ·  " + near.StationName);
                HudStyle.SetText(_statusDetailText, near.StatusText);
            }
            else
            {
                HudStyle.SetText(_statusTitleText, label);
                HudStyle.SetText(_statusDetailText, string.Empty);
            }

            if (_statusAccent != null) _statusAccent.color = accent;
        }

        private void UpdatePower()
        {
            if (_powerText == null) return;

            if (!ServiceLocator.TryGet(out PowerSystem power))
            {
                HudStyle.SetText(_powerText, string.Empty);
                SetActive(_powerPanel, false);
                return;
            }

            if (power.FailureActive)
            {
                HudStyle.SetText(_powerText, "SIN ENERGÍA (avería)");
                SetActive(_powerPanel, true);
            }
            else if (!power.HasPower)
            {
                HudStyle.SetText(_powerText, "SIN ENERGÍA");
                SetActive(_powerPanel, true);
            }
            else
            {
                HudStyle.SetText(_powerText, string.Empty);
                SetActive(_powerPanel, false);
            }

            if (_powerAccent != null) _powerAccent.color = HudStyle.Warn;
        }

        private void UpdateAlarmPulse()
        {
            if (_alarmText == null || string.IsNullOrEmpty(_alarmText.text)) return;

            float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 7f);
            _alarmText.color = new Color(_alarmBase.r, _alarmBase.g, _alarmBase.b, pulse);
            if (_alarmAccent != null)
                _alarmAccent.color = new Color(_alarmBase.r, _alarmBase.g, _alarmBase.b, 0.5f + 0.5f * pulse);
        }

        private void OnAlarmRaised()
        {
            _alarmBase = HudStyle.Alarm;
            HudStyle.SetText(_alarmText, "¡ALARMA!");
            _alarmUntil = Time.time + AlarmDuration;
            SetActive(_alarmPanel, true);
        }

        /// <summary>Eco del impacto en el casco (hito 5): sala y severidad, en el viewport de cada jugador.</summary>
        private void OnHullImpacted(float impulse, Vector3 point, HullZone zone, DamageLevel level)
        {
            string room = zone.ToString();
            if (ServiceLocator.TryGet(out IntegrityState integrity))
            {
                HullRoom state = integrity.GetRoom(zone);
                if (state != null) room = state.DisplayName;
            }

            HudStyle.SetText(_alarmText, level == DamageLevel.Extremo
                ? "¡CASCO DESTROZADO! · " + room
                : level == DamageLevel.Grave
                    ? "DAÑO GRAVE · " + room
                    : "Golpe en el casco · " + room);

            _alarmBase = level == DamageLevel.Leve
                ? new Color(1f, 0.85f, 0.4f)
                : new Color(1f, 0.42f, 0.32f);
            if (_alarmAccent != null) _alarmAccent.color = _alarmBase;

            _alarmUntil = Time.time + AlarmDuration;
            SetActive(_alarmPanel, true);
        }

        private void UpdateAlarm()
        {
            if (_alarmText == null) return;
            if (_alarmText.text.Length > 0 && Time.time >= _alarmUntil)
            {
                HudStyle.SetText(_alarmText, string.Empty);
                SetActive(_alarmPanel, false);
            }
        }

        // ------------------------------------------------------ banner (hito 6b)

        private void OnStationOccupied(IStation station, CrewController occupant)
        {
            if (crew == null || occupant != crew) return;

            _bannerTime = 0f;
            SetActive(_banner, true);
            HudStyle.SetText(_bannerTitle, station.StationName.ToUpper() + "  ·  J" + (SlotIndex + 1));
            HudStyle.SetText(_bannerHint, station.OperateHint);
            HudStyle.SetText(_releaseText, string.Empty);
        }

        private void OnStationReleased(IStation station, CrewController occupant)
        {
            if (crew == null || occupant != crew) return;

            _bannerTime = -1f;
            SetActive(_banner, false);
            HudStyle.SetText(_releaseText, "Soltaste " + station.StationName);
            _releaseText.color = new Color(HudStyle.TextSoft.r, HudStyle.TextSoft.g, HudStyle.TextSoft.b, 0f);
            _releaseUntil = Time.unscaledTime + 0.9f;
        }

        /// <summary>Animación del banner: pop elástico al aparecer y contenido vivo mientras se opera.</summary>
        private void UpdateBanner(float dt)
        {
            if (_banner == null || !_banner.activeSelf) return;

            if (crew != null && crew.OccupiedStation != null)
            {
                // La ayuda puede cambiar (por ejemplo, el timón averiado).
                HudStyle.SetText(_bannerHint, crew.OccupiedStation.OperateHint);
                HudStyle.SetText(_bannerTitle,
                    crew.OccupiedStation.StationName.ToUpper() + "  ·  J" + (SlotIndex + 1));
            }

            if (_bannerTime < 0f) return;

            _bannerTime += dt;
            float t = Mathf.Min(_bannerTime / 0.45f, 1f);

            // Rebote amortiguado: entra grande (1.3) y se asienta en 1.
            float bounce = 0.3f * Mathf.Exp(-6f * t) * Mathf.Cos(14f * t);
            _bannerRect.localScale = Vector3.one * (1f + bounce);

            Color player = HudStyle.PlayerColor(SlotIndex);
            if (_bannerIcon != null) _bannerIcon.color = player;
            if (_bannerAccentTop != null) _bannerAccentTop.color = player;
            if (_bannerAccentBottom != null) _bannerAccentBottom.color = player;
        }

        private void UpdateReleaseFlash()
        {
            if (_releaseText == null || _releaseText.text.Length == 0) return;

            float remaining = _releaseUntil - Time.unscaledTime;
            if (remaining <= 0f)
            {
                HudStyle.SetText(_releaseText, string.Empty);
                return;
            }

            float fade = Mathf.Clamp01(remaining / 0.9f);
            _releaseText.color = new Color(HudStyle.TextSoft.r, HudStyle.TextSoft.g, HudStyle.TextSoft.b, fade);
        }

        // -------------------------------------------------- pantalla del sónar

        /// <summary>
        /// La pantalla del sónar solo se ve mientras este tripulante ocupa la
        /// estación de sónar de la sala de sensores.
        /// </summary>
        private void UpdateScopeVisibility()
        {
            bool show = crew != null && crew.OccupiedStation is SonarStation;
            if (show == _scopeVisible) return;

            _scopeVisible = show;
            SetActive(_scope, show);
            SetActive(_scopeLabel, show);

            // Al abrir, estado correcto al instante (avería, energía, señal).
            if (show) UpdateScopeStatus();
        }

        private void OnSonarContactsUpdated(System.Collections.Generic.IReadOnlyList<SonarContact> contacts)
        {
            _contacts = contacts != null ? System.Linq.Enumerable.ToArray(contacts) : null;
            _lastContactsTime = Time.time;
            RefreshBlips();
        }

        private void UpdateScopeStatus()
        {
            if (!_scopeVisible) return;
            if (crew == null) return;

            bool damaged = ServiceLocator.TryGet(out IntegrityState integrity)
                && integrity.GetRoom(HullZone.Sensores) is { HasSevereDamage: true };
            bool noPower = ServiceLocator.TryGet(out PowerSystem power) && !power.HasPower;
            bool stale = Time.time - _lastContactsTime > SonarStaleSeconds;

            if (damaged)
            {
                ShowScopeStatus("SÓNAR AVERIADO", HudStyle.Alarm);
                HudStyle.SetText(_scopeLabel, "SÓNAR AVERIADO");
            }
            else if (noPower)
            {
                ShowScopeStatus("SIN ENERGÍA", HudStyle.Warn);
                HudStyle.SetText(_scopeLabel, "SÓNAR SIN ENERGÍA");
            }
            else if (stale)
            {
                ShowScopeStatus("SIN SEÑAL", HudStyle.TextSoft);
                HudStyle.SetText(_scopeLabel, "SÓNAR");
            }
            else
            {
                ShowScopeStatus(string.Empty, Color.white);
                int count = _contacts != null ? _contacts.Length : 0;
                HudStyle.SetText(_scopeLabel, count == 0
                    ? "SÓNAR · sin contactos"
                    : "SÓNAR · " + count + (count == 1 ? " contacto" : " contactos"));
            }
        }

        private void ShowScopeStatus(string message, Color color)
        {
            HudStyle.SetText(_scopeStatusText, message);
            _scopeStatusText.color = color;

            bool show = message.Length > 0;
            for (int i = 0; i < MaxBlips; i++)
            {
                if (_blips[i] != null && _blips[i].gameObject.activeSelf != !show)
                    _blips[i].gameObject.SetActive(!show);
            }
        }

        /// <summary>Coloca los blips del último barrido alrededor del casco, con la proa arriba.</summary>
        private void RefreshBlips()
        {
            if (_contacts == null) return;
            if (!ServiceLocator.TryGet(out ISubmarinePose pose)) return;

            Vector3 hull = pose.MapPosition;
            float yawRad = pose.Yaw * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(Mathf.Sin(yawRad), Mathf.Cos(yawRad));
            Vector2 right = new Vector2(Mathf.Cos(yawRad), -Mathf.Sin(yawRad));

            float radius = sonarScopeRange <= 1f ? 120f : sonarScopeRange;

            int count = Mathf.Min(_contacts.Length, MaxBlips);
            for (int i = 0; i < count; i++)
            {
                SonarContact contact = _contacts[i];
                Vector2 relative = new Vector2(contact.MapPosition.x - hull.x, contact.MapPosition.z - hull.z);

                float u = Vector2.Dot(relative, right) / radius;
                float v = Vector2.Dot(relative, forward) / radius;

                float magnitude = Mathf.Sqrt(u * u + v * v);
                bool edge = magnitude > 0.95f;
                if (magnitude > 0.95f)
                {
                    u *= 0.95f / magnitude;
                    v *= 0.95f / magnitude;
                }

                Image blip = _blips[i];
                blip.gameObject.SetActive(true);
                blip.rectTransform.anchoredPosition = new Vector2(u * 122f, v * 122f);
                blip.color = contact.Kind == SonarContactKind.Hazard
                    ? new Color(1f, 0.42f, 0.28f, edge ? 0.5f : 1f)
                    : new Color(0.35f, 0.9f, 1f, edge ? 0.5f : 0.95f);
                blip.rectTransform.sizeDelta = contact.Kind == SonarContactKind.Hazard
                    ? new Vector2(20f, 20f)
                    : new Vector2(16f, 16f);
            }

            for (int i = count; i < MaxBlips; i++)
            {
                if (_blips[i] != null && _blips[i].gameObject.activeSelf)
                    _blips[i].gameObject.SetActive(false);
            }
        }

        // ---------------------------------------------------------------- utils

        private static void SetActive(Component target, bool active)
        {
            if (target != null && target.gameObject.activeSelf != active)
                target.gameObject.SetActive(active);
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
                target.SetActive(active);
        }

        private static string Describe(StationAvailability availability)
        {
            switch (availability)
            {
                case StationAvailability.OccupiedBySelf:
                    return "en uso";
                case StationAvailability.OccupiedByOther:
                    return "ocupada";
                case StationAvailability.NoPower:
                    return "sin energía";
                case StationAvailability.OutOfService:
                    return "averiada";
                case StationAvailability.Blocked:
                    return "bloqueada";
                case StationAvailability.Available:
                    return "disponible";
                default:
                    return "no disponible";
            }
        }
    }
}
