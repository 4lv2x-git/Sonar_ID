using UnityEngine;
using UnityEngine.UI;
using SonarCrew.Core;
using SonarCrew.Submarine;

namespace SonarCrew.UI
{
    /// <summary>
    /// Pantalla de resultado (hito 4 y 5): victoria al recuperar el tesoro y
    /// derrota por daño extremo o inundación. Se muestra cuando `GameFlow` deja
    /// de estar jugando y recuerda cómo reiniciar. Se construye en tiempo de
    /// ejecución, como el resto del HUD provisional, para no depender de prefabs
    /// ni de TextMeshPro.
    /// </summary>
    public class VictoryHUD : MonoBehaviour
    {
        private const int CanvasSortingOrder = 100;

        private static Font _font;

        private Canvas _canvas;
        private Text _title;
        private Text _subtitle;
        private Text _hint;

        private void Awake()
        {
            Build();
            SetVisible(false);
        }

        private void Update()
        {
            GameState state = ServiceLocator.TryGet(out GameFlow flow) ? flow.State : GameState.Boot;

            if (state == GameState.Victory)
            {
                SetText(_title, "¡TESORO RECUPERADO!");
                _title.color = new Color(1f, 0.84f, 0.35f);
                SetText(_subtitle, "La tripulación vuelve a casa con el cofre.");
                SetVisible(true);
            }
            else if (state == GameState.Defeat)
            {
                SetText(_title, "SUBMARINO PERDIDO");
                _title.color = new Color(1f, 0.42f, 0.35f);
                SetText(_subtitle, DescribeDefeat());
                SetVisible(true);
            }
            else
            {
                SetVisible(false);
            }
        }

        private static string DescribeDefeat()
        {
            if (!ServiceLocator.TryGet(out IntegrityState integrity))
                return "El casco no ha resistido.";

            switch (integrity.DefeatReason)
            {
                case DefeatReason.Flooding:
                    return "El agua ha llenado el submarino: no queda aire.";
                case DefeatReason.ExtremeDamage:
                    return "El casco se ha partido en dos: no hay nada que hacer.";
                default:
                    return "El casco no ha resistido.";
            }
        }

        private void SetVisible(bool visible)
        {
            if (_canvas != null && _canvas.enabled != visible)
                _canvas.enabled = visible;
        }

        private void Build()
        {
            GameObject canvasObject = new GameObject("HUD_Resultado", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = CanvasSortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            GameObject backdrop = new GameObject("Fondo", typeof(RectTransform), typeof(Image));
            RectTransform backdropRect = backdrop.GetComponent<RectTransform>();
            backdropRect.SetParent(canvasObject.transform, false);
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            Image backdropImage = backdrop.GetComponent<Image>();
            backdropImage.color = new Color(0.02f, 0.06f, 0.09f, 0.82f);
            backdropImage.raycastTarget = false;

            _title = CreateText(backdrop.transform, "Titulo", 64, new Color(1f, 0.84f, 0.35f), TextAnchor.MiddleCenter);
            Anchor(_title.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 70f), new Vector2(0f, 110f));

            _subtitle = CreateText(backdrop.transform, "Motivo", 28, new Color(0.88f, 0.93f, 1f), TextAnchor.MiddleCenter);
            Anchor(_subtitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -10f), new Vector2(0f, 60f));

            _hint = CreateText(backdrop.transform, "Ayuda", 30, Color.white, TextAnchor.MiddleCenter);
            Anchor(_hint.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -90f), new Vector2(0f, 60f));
            _hint.text = "[Y] volver a jugar";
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
