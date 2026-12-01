using System.Text;
using UnityEngine;
using UnityEngine.UI;
using SonarCrew.Core;
using SonarCrew.Submarine;

namespace SonarCrew.UI
{
    /// <summary>
    /// Panel de integridad compartido (hito 5, versión inicial): nivel de agua,
    /// chapas disponibles y estado de las cinco salas del casco, aquí dentro, en
    /// la sala estática. Cada impacto del casco deja además un aviso con la sala
    /// y la severidad, que es el eco inmediato de la colisión en el interior.
    /// Se construye en tiempo de ejecución, como el resto del HUD provisional
    /// (uGUI, sin TextMeshPro). El HUD definitivo con la vista de águila llega en
    /// el hito 6b.
    /// </summary>
    public class IntegrityHUD : MonoBehaviour
    {
        private const int CanvasSortingOrder = 50;

        /// <summary>Los textos se refrescan a 10 Hz, igual que el HUD de estación.</summary>
        private const float RefreshInterval = 0.1f;

        private const float ImpactMessageDuration = 4f;

        private static Font _font;

        private readonly StringBuilder _builder = new StringBuilder(256);

        private Text _waterText;
        private Text _platesText;
        private Text _roomsText;
        private Text _impactText;
        private Image _waterFill;
        private RectTransform _waterFillRect;
        private float _refreshTimer;
        private float _impactUntil;

        private void Awake()
        {
            Build();
        }

        private void OnEnable()
        {
            GameEvents.HullImpacted += OnHullImpacted;
        }

        private void OnDisable()
        {
            GameEvents.HullImpacted -= OnHullImpacted;
        }

        private void Update()
        {
            if (_impactText != null && _impactText.text.Length > 0 && Time.time >= _impactUntil)
                _impactText.text = string.Empty;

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
                SetText(_waterText, string.Empty);
                SetText(_platesText, string.Empty);
                SetText(_roomsText, string.Empty);
                return;
            }

            float level = flooding.WaterLevel;
            SetText(_waterText, "AGUA " + Mathf.RoundToInt(level * 100f) + "%  ·  FUGAS " + flooding.OpenLeaks +
                                (flooding.WaterNeverFalls ? "  ·  el agua no baja" : string.Empty));

            if (_waterFill != null)
                _waterFill.color = level >= 0.75f
                    ? new Color(0.95f, 0.35f, 0.25f, 0.95f)
                    : new Color(0.25f, 0.65f, 0.95f, 0.9f);

            if (_waterFillRect != null)
                _waterFillRect.anchorMax = new Vector2(Mathf.Clamp01(level), 1f);

            SetText(_platesText, "CHAPAS " + flooding.Plates + " / " + flooding.PlateCapacity);

            _builder.Clear();
            foreach (HullRoom room in integrity.Rooms)
            {
                if (room == null) continue;
                if (_builder.Length > 0) _builder.Append('\n');
                _builder.Append(room.DisplayName);
                _builder.Append("  ·  ");
                _builder.Append(Describe(room.Damage));
                if (flooding.HasLeak(room.Zone)) _builder.Append("  ·  fuga");
            }
            SetText(_roomsText, _builder.ToString());
        }

        private void OnHullImpacted(float impulse, Vector3 point, HullZone zone, DamageLevel level)
        {
            if (_impactText == null) return;

            string room = ServiceLocator.TryGet(out IntegrityState integrity)
                ? DescribeRoom(integrity, zone)
                : zone.ToString();

            _impactText.text = level == DamageLevel.Extremo
                ? "¡CASCO DESTROZADO! · " + room
                : level == DamageLevel.Grave
                    ? "DAÑO GRAVE · " + room
                    : "Golpe en el casco · " + room;

            _impactText.color = level == DamageLevel.Leve
                ? new Color(1f, 0.85f, 0.4f)
                : new Color(1f, 0.42f, 0.32f);
            _impactUntil = Time.time + ImpactMessageDuration;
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

        private void Build()
        {
            GameObject canvasObject = new GameObject("HUD_Integridad", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            Transform root = canvasObject.transform;

            // Agua: barra fija en la parte inferior y su relleno por anclaje.
            GameObject waterBar = new GameObject("BarraAgua", typeof(RectTransform), typeof(Image));
            RectTransform waterBarRect = waterBar.GetComponent<RectTransform>();
            waterBarRect.SetParent(root, false);
            Anchor(waterBarRect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 74f), new Vector2(560f, 26f));
            Image waterBarImage = waterBar.GetComponent<Image>();
            waterBarImage.color = new Color(0.05f, 0.08f, 0.1f, 0.75f);
            waterBarImage.raycastTarget = false;

            GameObject fill = new GameObject("Relleno", typeof(RectTransform), typeof(Image));
            _waterFillRect = fill.GetComponent<RectTransform>();
            _waterFillRect.SetParent(waterBarRect, false);
            _waterFillRect.anchorMin = Vector2.zero;
            _waterFillRect.anchorMax = new Vector2(0f, 1f);
            _waterFillRect.offsetMin = new Vector2(2f, 2f);
            _waterFillRect.offsetMax = new Vector2(-2f, -2f);
            _waterFill = fill.GetComponent<Image>();
            _waterFill.color = new Color(0.25f, 0.65f, 0.95f, 0.9f);
            _waterFill.raycastTarget = false;

            _waterText = CreateText(root, "TextoAgua", 20, Color.white, TextAnchor.MiddleCenter);
            Anchor(_waterText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 104f), new Vector2(760f, 28f));

            _platesText = CreateText(root, "TextoChapas", 20, new Color(0.9f, 0.94f, 1f), TextAnchor.MiddleCenter);
            Anchor(_platesText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(560f, 28f));

            // Salas: esquina superior derecha, estado de los cinco compartimentos.
            _roomsText = CreateText(root, "TextoSalas", 18, new Color(0.86f, 0.92f, 1f), TextAnchor.UpperRight);
            Anchor(_roomsText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -18f), new Vector2(620f, 180f));

            _impactText = CreateText(root, "TextoImpacto", 30, new Color(1f, 0.5f, 0.4f), TextAnchor.MiddleCenter);
            Anchor(_impactText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1200f, 44f));

            _waterText.text = string.Empty;
            _platesText.text = string.Empty;
            _roomsText.text = string.Empty;
            _impactText.text = string.Empty;
        }

        private static Text CreateText(Transform parent, string objectName, int fontSize, Color color, TextAnchor alignment)
        {
            GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);

            Text text = textObject.GetComponent<Text>();
            text.font = HudFont;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static void Anchor(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }

        /// <summary>Escribe solo si el texto cambia: uGUI reconstruye la malla en cada asignación.</summary>
        private static void SetText(Text target, string value)
        {
            if (target != null && target.text != value)
                target.text = value;
        }

        private static Font HudFont
        {
            get
            {
                if (_font != null) return _font;

                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_font == null)
                    _font = Font.CreateDynamicFontFromOSFont("Arial", 18);
                return _font;
            }
        }
    }
}
