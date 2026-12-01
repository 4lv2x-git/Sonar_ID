using UnityEngine;
using UnityEngine.UI;
using SonarCrew.Core;
using SonarCrew.Submarine;

namespace SonarCrew.UI
{
    /// <summary>
    /// Pantalla de resultado (hito 4 y 5, vestida en el 6b): victoria al
    /// recuperar el tesoro y derrota por daño extremo o inundación. Se muestra
    /// cuando `GameFlow` deja de estar jugando y recuerda cómo reiniciar.
    /// Tipografía grande con contorno y banda de color (HudStyle, hito 6b).
    /// </summary>
    public class VictoryHUD : MonoBehaviour
    {
        private const int CanvasSortingOrder = 100;

        private Canvas _canvas;
        private Text _title;
        private Text _subtitle;
        private Text _hint;
        private Image _titleBand;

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
                HudStyle.SetText(_title, "¡TESORO RECUPERADO!");
                _title.color = new Color(1f, 0.84f, 0.35f);
                if (_titleBand != null) _titleBand.color = new Color(0.95f, 0.7f, 0.2f, 0.22f);
                HudStyle.SetText(_subtitle, "La tripulación vuelve a casa con el cofre.");
                SetVisible(true);
            }
            else if (state == GameState.Defeat)
            {
                HudStyle.SetText(_title, "SUBMARINO PERDIDO");
                _title.color = new Color(1f, 0.42f, 0.35f);
                if (_titleBand != null) _titleBand.color = new Color(0.9f, 0.25f, 0.18f, 0.25f);
                HudStyle.SetText(_subtitle, DescribeDefeat());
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
            Canvas canvas = HudStyle.CreateCanvas("HUD_Resultado", transform, CanvasSortingOrder);
            _canvas = canvas;
            Transform root = canvas.transform;

            GameObject backdrop = new GameObject("Fondo", typeof(RectTransform), typeof(Image));
            RectTransform backdropRect = backdrop.GetComponent<RectTransform>();
            backdropRect.SetParent(root, false);
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            Image backdropImage = backdrop.GetComponent<Image>();
            backdropImage.color = new Color(0.02f, 0.06f, 0.09f, 0.86f);
            backdropImage.raycastTarget = false;

            // Banda de color detrás del título: da presencia al mensaje sin
            // tapar lo que pasa detrás (sigue siendo translúcida).
            _titleBand = HudStyle.CreateSolid(backdrop.transform, "Banda", new Vector2(0f, 0.5f),
                new Vector2(1f, 0.5f), new Color(0.95f, 0.7f, 0.2f, 0.22f));
            _titleBand.rectTransform.offsetMin = new Vector2(0f, -96f);
            _titleBand.rectTransform.offsetMax = new Vector2(0f, 96f);

            _title = HudStyle.CreateText(backdrop.transform, "Titulo", 76, new Color(1f, 0.84f, 0.35f),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_title.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 96f), new Vector2(0f, 110f));

            _subtitle = HudStyle.CreateText(backdrop.transform, "Motivo", 32, new Color(0.88f, 0.93f, 1f),
                TextAnchor.MiddleCenter, FontStyle.Normal);
            HudStyle.Anchor(_subtitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(0f, 56f));

            _hint = HudStyle.CreateText(backdrop.transform, "Ayuda", 36, Color.white,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            HudStyle.Anchor(_hint.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, -84f), new Vector2(0f, 60f));
            _hint.text = "[Y] volver a jugar";
        }
    }
}
