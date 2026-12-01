using System.Text;
using UnityEngine;
using UnityEngine.UI;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.UI
{
    /// <summary>
    /// Panel de integridad compartido (hito 5, vestido en el 6b): la vista de
    /// águila esquemática de AGENTS.md §5 (cada sala es una caseta coloreada por
    /// su daño, con gota azul si tiene fuga y apagada si no le llega energía)
    /// se consulta en la mesa de la sala de información: solo se muestra
    /// mientras alguien ocupa esa estación. La barra de agua y el contador de
    /// chapas son globales y van en la fila inferior, con el aviso de las
    /// estaciones del HUD por jugador por encima. Cada impacto del casco se
    /// avisa en el HUD de cada jugador. Tipografía grande (HudStyle, hito 6b).
    /// Se construye en tiempo de ejecución, como el resto del HUD.
    /// </summary>
    public class IntegrityHUD : MonoBehaviour
    {
        private const int CanvasSortingOrder = 50;

        /// <summary>Los textos se refrescan a 10 Hz, igual que el HUD de estación.</summary>
        private const float RefreshInterval = 0.1f;

        /// <summary>Etiquetas cortas de la vista de águila, en el orden del enum HullZone.</summary>
        private static readonly string[] RoomLabels = { "MANDOS", "SENSORES", "MÁQUINAS", "INFO.", "GANCHO" };

        private readonly StringBuilder _builder = new StringBuilder(256);

        private Text _waterText;
        private Text _platesText;
        private Text _roomsText;
        private Image _waterFill;
        private RectTransform _waterFillRect;
        private Image _waterBarImage;
        private float _refreshTimer;

        // Vista de águila (hito 6b): se abre al ocupar la mesa de información.
        private readonly Image[] _roomBoxes = new Image[5];
        private readonly Image[] _roomAccents = new Image[5];
        private readonly Image[] _leakDots = new Image[5];
        private GameObject _eaglePanel;

        private void Awake()
        {
            Build();
        }

        private void OnEnable()
        {
            GameEvents.StationOccupied += OnStationOccupied;
            GameEvents.StationReleased += OnStationReleased;
        }

        private void OnDisable()
        {
            GameEvents.StationOccupied -= OnStationOccupied;
            GameEvents.StationReleased -= OnStationReleased;
        }

        /// <summary>La vista de águila se consulta en la estación de la sala de información.</summary>
        private void OnStationOccupied(IStation station, CrewController crew)
        {
            if (station is MapTableStation)
                SetEagleVisible(true);
        }

        private void OnStationReleased(IStation station, CrewController crew)
        {
            if (station is MapTableStation)
                SetEagleVisible(false);
        }

        private void SetEagleVisible(bool visible)
        {
            if (_eaglePanel != null && _eaglePanel.activeSelf != visible)
                _eaglePanel.SetActive(visible);
        }

        private void Update()
        {
            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer > 0f) return;
            _refreshTimer = RefreshInterval;

            Refresh();
        }

        private void Refresh()
        {
            if (!ServiceLocator.TryGet(out FloodingSystem flooding) ||
                !ServiceLocator.TryGet(out IntegrityState integrity))
            {
                HudStyle.SetText(_waterText, string.Empty);
                HudStyle.SetText(_platesText, string.Empty);
                HudStyle.SetText(_roomsText, string.Empty);
                return;
            }

            float level = flooding.WaterLevel;
            bool critical = level >= 0.75f;
            HudStyle.SetText(_waterText, "AGUA " + Mathf.RoundToInt(level * 100f) + "%  ·  FUGAS " + flooding.OpenLeaks +
                                (flooding.WaterNeverFalls ? "  ·  el agua no baja" : string.Empty));

            if (_waterFill != null)
                _waterFill.color = critical
                    ? new Color(0.95f, 0.35f, 0.25f, 0.95f)
                    : new Color(0.25f, 0.66f, 0.95f, 0.92f);

            if (_waterBarImage != null)
                _waterBarImage.color = critical
                    ? new Color(0.35f, 0.08f, 0.06f, 0.8f)
                    : HudStyle.PanelDarker;

            if (_waterFillRect != null)
                _waterFillRect.anchorMax = new Vector2(Mathf.Clamp01(level), 1f);

            HudStyle.SetText(_platesText, "CHAPAS " + flooding.Plates + " / " + flooding.PlateCapacity);

            _builder.Clear();
            for (int i = 0; i < 5; i++)
            {
                HullZone zone = (HullZone)i;
                HullRoom room = integrity.GetRoom(zone);
                if (room == null) continue;

                if (_builder.Length > 0) _builder.Append('\n');
                _builder.Append(room.DisplayName);
                _builder.Append("  ·  ");
                _builder.Append(Describe(room.Damage));
                if (flooding.HasLeak(zone)) _builder.Append("  ·  fuga");
                if (!room.HasPower) _builder.Append("  ·  sin energía");

                RefreshRoomBox(i, room.Damage, room.HasPower, flooding.HasLeak(zone));
            }
            HudStyle.SetText(_roomsText, _builder.ToString());
        }

        /// <summary>Colorea la caseta de una sala en la vista de águila según su estado.</summary>
        private void RefreshRoomBox(int index, DamageLevel damage, bool hasPower, bool leak)
        {
            Image box = _roomBoxes[index];
            Image accent = _roomAccents[index];
            if (box == null) return;

            Color fill;
            Color edge;
            if (!hasPower)
            {
                fill = new Color(0.16f, 0.17f, 0.2f, 0.75f);
                edge = new Color(0.5f, 0.5f, 0.5f, 0.9f);
            }
            else
            {
                switch (damage)
                {
                    case DamageLevel.Grave:
                        fill = new Color(0.62f, 0.16f, 0.12f, 0.85f);
                        edge = HudStyle.Alarm;
                        break;
                    case DamageLevel.Leve:
                        fill = new Color(0.55f, 0.35f, 0.1f, 0.8f);
                        edge = HudStyle.Warn;
                        break;
                    default:
                        fill = new Color(0.1f, 0.32f, 0.18f, 0.7f);
                        edge = HudStyle.Good;
                        break;
                }
            }

            box.color = fill;
            if (accent != null) accent.color = edge;

            if (_leakDots[index] != null)
                _leakDots[index].gameObject.SetActive(leak);
        }

        private static string DescribeRoom(IntegrityState integrity, HullZone zone)
        {
            HullRoom room = integrity.GetRoom(zone);
            return room != null ? room.DisplayName : zone.ToString();
        }

        private static string Describe(DamageLevel level)
        {
            switch (level)
            {
                case DamageLevel.Leve: return "golpe leve";
                case DamageLevel.Grave: return "DAÑO GRAVE";
                case DamageLevel.Extremo: return "DAÑO EXTREMO";
                default: return "sin daños";
            }
        }

        // ------------------------------------------------------------- montaje

        private void Build()
        {
            Canvas canvas = HudStyle.CreateCanvas("HUD_Integridad", transform, CanvasSortingOrder);
            Transform root = canvas.transform;

            BuildEagleView(root);
            BuildWaterBar(root);
        }

        /// <summary>Vista de águila: silueta del casco con una caseta por sala.</summary>
        private void BuildEagleView(Transform root)
        {
            Image panel = HudStyle.CreatePanel(root, "VistaAguila", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(700f, 392f),
                HudStyle.PanelDark, HudStyle.Water, 4f);
            _eaglePanel = panel.gameObject;
            _eaglePanel.SetActive(false);

            Text title = HudStyle.CreateText(panel.transform, "Titulo", 24, HudStyle.TextSoft,
                TextAnchor.UpperLeft, FontStyle.Bold);
            HudStyle.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 1f), new Vector2(22f, -14f), new Vector2(660f, 36f));
            title.text = "INTEGRIDAD DEL CASCO";

            // Casco: proa y popa en cuña y una vela (torreta) sobre el centro.
            Image bow = HudStyle.CreateSolid(panel.transform, "Proa", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Color(0.2f, 0.26f, 0.32f, 0.85f));
            bow.rectTransform.pivot = new Vector2(1f, 0.5f);
            bow.rectTransform.anchoredPosition = new Vector2(-264f, 26f);
            bow.rectTransform.sizeDelta = new Vector2(54f, 22f);
            bow.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);

            Image stern = HudStyle.CreateSolid(panel.transform, "Popa", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Color(0.2f, 0.26f, 0.32f, 0.85f));
            stern.rectTransform.pivot = new Vector2(0f, 0.5f);
            stern.rectTransform.anchoredPosition = new Vector2(264f, 26f);
            stern.rectTransform.sizeDelta = new Vector2(44f, 22f);
            stern.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);

            Image hull = HudStyle.CreateSolid(panel.transform, "Casco", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Color(0.2f, 0.26f, 0.32f, 0.85f));
            hull.rectTransform.anchoredPosition = new Vector2(0f, 26f);
            hull.rectTransform.sizeDelta = new Vector2(528f, 92f);

            Image sail = HudStyle.CreateSolid(panel.transform, "Vela", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Color(0.24f, 0.3f, 0.37f, 0.9f));
            sail.rectTransform.anchoredPosition = new Vector2(0f, 92f);
            sail.rectTransform.sizeDelta = new Vector2(104f, 40f);

            // Cinco casetas, una por sala, en el orden del enum.
            const float boxWidth = 92f;
            const float boxHeight = 66f;
            const float gap = 14f;
            float startX = -2f * (boxWidth + gap);

            for (int i = 0; i < 5; i++)
            {
                float x = startX + i * (boxWidth + gap);

                Image room = HudStyle.CreateSolid(panel.transform, "Sala" + RoomLabels[i],
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.1f, 0.32f, 0.18f, 0.7f));
                room.rectTransform.anchoredPosition = new Vector2(x, 26f);
                room.rectTransform.sizeDelta = new Vector2(boxWidth, boxHeight);
                _roomBoxes[i] = room;

                // Marco superior del color del estado.
                Image frame = HudStyle.CreateSolid(room.transform, "Marco",
                    new Vector2(0f, 1f), new Vector2(1f, 1f), HudStyle.Good);
                frame.rectTransform.offsetMin = new Vector2(0f, -5f);
                frame.rectTransform.offsetMax = new Vector2(0f, 0f);
                _roomAccents[i] = frame;

                // Gota de fuga: círculo azul en la esquina de la caseta.
                Image leak = HudStyle.CreateCircle(room.transform, "Fuga", new Vector2(0.5f, 0.5f),
                    new Vector2(boxWidth * 0.5f - 12f, boxHeight * 0.5f - 12f), new Vector2(17f, 17f),
                    new Color(0.3f, 0.75f, 1f, 0.95f));
                leak.gameObject.SetActive(false);
                _leakDots[i] = leak;

                Text label = HudStyle.CreateText(panel.transform, "Etiqueta" + i, 17,
                    HudStyle.TextSoft, TextAnchor.UpperCenter, FontStyle.Bold);
                HudStyle.Anchor(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 1f), new Vector2(x, -30f), new Vector2(boxWidth + 12f, 24f));
                label.text = RoomLabels[i];
            }

            // Detalle por sala debajo del esquema.
            _roomsText = HudStyle.CreateText(panel.transform, "TextoSalas", 21, HudStyle.TextSoft,
                TextAnchor.UpperLeft, FontStyle.Normal);
            HudStyle.Anchor(_roomsText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 0f), new Vector2(22f, 18f), new Vector2(656f, 92f));
            _roomsText.text = string.Empty;
        }

        private void BuildWaterBar(Transform root)
        {
            // Fila inferior compartida: la barra de agua va donde estaba el
            // contador de chapas (pegada al borde inferior) y el contador queda
            // a su lado, a la derecha. El aviso de las estaciones del HUD por
            // jugador va por encima de esta fila.
            _waterBarImage = HudStyle.CreatePanel(root, "BarraAgua", new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, 48f), new Vector2(720f, 34f),
                HudStyle.PanelDarker, HudStyle.Water, 3f);

            GameObject fill = new GameObject("Relleno", typeof(RectTransform), typeof(Image));
            _waterFillRect = fill.GetComponent<RectTransform>();
            _waterFillRect.SetParent(_waterBarImage.transform, false);
            _waterFillRect.anchorMin = Vector2.zero;
            _waterFillRect.anchorMax = new Vector2(0f, 1f);
            _waterFillRect.offsetMin = new Vector2(3f, 3f);
            _waterFillRect.offsetMax = new Vector2(-3f, -3f);
            _waterFill = fill.GetComponent<Image>();
            _waterFill.color = new Color(0.25f, 0.66f, 0.95f, 0.92f);
            _waterFill.raycastTarget = false;

            _waterText = HudStyle.CreateText(_waterBarImage.transform, "TextoAgua", 24, Color.white,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_waterText.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _waterText.text = string.Empty;

            _platesText = HudStyle.CreateText(root, "TextoChapas", 23, HudStyle.TextSoft,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_platesText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0.5f), new Vector2(480f, 48f), new Vector2(200f, 32f));
            _platesText.text = string.Empty;
        }
    }
}
