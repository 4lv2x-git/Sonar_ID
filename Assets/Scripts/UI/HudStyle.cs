using UnityEngine;
using UnityEngine.UI;

namespace SonarCrew.UI
{
    /// <summary>
    /// Estilo compartido del HUD (hito 6b): paleta por jugador, fuente común y
    /// fábricas de paneles y textos grandes con contorno para que se lean sobre
    /// el mundo 3D. Todo uGUI construido en runtime, como el resto del HUD
    /// (sin TextMeshPro ni assets de escena).
    /// </summary>
    public static class HudStyle
    {
        /// <summary>Color de cada slot J1-J4: azul, ámbar, rosa y verde.</summary>
        private static readonly Color[] PlayerPalette =
        {
            Hex(0x35C9FF),
            Hex(0xFFB03A),
            Hex(0xFF6FA5),
            Hex(0x7BE07B)
        };

        public static readonly Color PanelDark = Hex(0x07111C, 0.80f);
        public static readonly Color PanelDarker = Hex(0x04090F, 0.88f);
        public static readonly Color PanelRed = Hex(0x320D0B, 0.88f);
        public static readonly Color PanelAmber = Hex(0x33200A, 0.88f);
        public static readonly Color Alarm = Hex(0xFF5240);
        public static readonly Color Warn = Hex(0xFFB03A);
        public static readonly Color Good = Hex(0x7BE07B);
        public static readonly Color TextSoft = Hex(0xC9E4FF);
        public static readonly Color Water = Hex(0x3FA9E8);

        private static Font _font;
        private static Sprite _circle;

        public static Color PlayerColor(int slot)
        {
            return PlayerPalette[Mathf.Clamp(slot, 0, PlayerPalette.Length - 1)];
        }

        public static Font HudFont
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

        /// <summary>Sprite circular blanco suavizado, para el sónar y los puntos de fuga.</summary>
        public static Sprite CircleSprite
        {
            get
            {
                if (_circle != null) return _circle;

                const int size = 96;
                Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "HUD_Circulo",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };

                float center = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                        // Borde de dos píxeles para que no diente en tamaños grandes.
                        float alpha = Mathf.Clamp01((center - distance) / 2f + 0.5f);
                        texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }

                texture.Apply(false, true);
                _circle = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
                return _circle;
            }
        }

        /// <summary>Canvas overlay con la escala de referencia de todo el HUD.</summary>
        public static Canvas CreateCanvas(string name, Transform parent, int sortingOrder)
        {
            GameObject canvasObject = new GameObject(name, typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(parent, false);

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        /// <summary>Panel plano translúcido con dos barras de acento arriba y abajo.</summary>
        public static Image CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 offset, Vector2 size, Color color, Color accent, float accentHeight)
        {
            GameObject panelObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = panelObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Anchor(rect, anchorMin, anchorMax, pivot, offset, size);

            Image image = panelObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;

            if (accentHeight > 0f && accent.a > 0f)
            {
                Image top = CreateSolid(rect, "AcentoArriba", new Vector2(0f, 1f), new Vector2(1f, 1f), Color.white);
                top.color = accent;
                top.rectTransform.offsetMin = new Vector2(0f, -accentHeight);
                top.rectTransform.offsetMax = new Vector2(0f, 0f);

                Image bottom = CreateSolid(rect, "AcentoAbajo", new Vector2(0f, 0f), new Vector2(1f, 0f), Color.white);
                bottom.color = accent;
                bottom.rectTransform.offsetMin = new Vector2(0f, 0f);
                bottom.rectTransform.offsetMax = new Vector2(0f, accentHeight);
            }

            return image;
        }

        /// <summary>Imagen sólida anclada dentro de un padre (sin raycast).</summary>
        public static Image CreateSolid(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color color)
        {
            GameObject imageObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = imageObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = imageObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Texto grande con contorno y sombra: legible sobre cualquier fondo.</summary>
        public static Text CreateText(Transform parent, string name, int fontSize, Color color,
            TextAnchor alignment, FontStyle style = FontStyle.Normal, bool outline = true)
        {
            GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(Text));
            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);

            Text text = textObject.GetComponent<Text>();
            text.font = HudFont;
            text.fontSize = Mathf.Max(10, fontSize);
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            if (outline)
            {
                Outline contour = textObject.AddComponent<Outline>();
                contour.effectColor = new Color(0f, 0f, 0f, 0.85f);
                contour.effectDistance = new Vector2(1.6f, -1.6f);
                contour.useGraphicAlpha = false;

                Shadow shadow = textObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
                shadow.effectDistance = new Vector2(2.6f, -2.6f);
            }
            return text;
        }

        /// <summary>
        /// Imagen circular anclada al punto de pivote: `pivot` es a la vez el
        /// anchor (min y max) y la esquina de referencia del `offset` (por
        /// ejemplo, pivot (1,0) + offset (-186,186) = esquina inferior derecha,
        /// 186 px hacia dentro). Sin anchors explícitos, un RectTransform recién
        /// creado ancla al centro del padre (0.5,0.5) y el círculo acaba flotando
        /// en mitad del panel.
        /// </summary>
        public static Image CreateCircle(Transform parent, string name, Vector2 pivot, Vector2 offset,
            Vector2 size, Color color)
        {
            GameObject circleObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = circleObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = pivot;
            rect.anchorMax = pivot;
            rect.pivot = pivot;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;

            Image image = circleObject.GetComponent<Image>();
            image.sprite = CircleSprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static void Anchor(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }

        /// <summary>Escribe solo si el texto cambia: uGUI reconstruye la malla en cada asignación.</summary>
        public static void SetText(Text target, string value)
        {
            if (target != null && target.text != value)
                target.text = value;
        }

        private static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
        }
    }
}
