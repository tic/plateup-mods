using Kitchen.Modules;
using TMPro;
using UnityEngine;

namespace FoodTruckFrenzy.Hud.Style
{
    // Thin handles on the vanilla pieces the styled HUD is made of. Positions are in the UI container's units (the UI
    // camera's orthographic space: 10 units from the bottom to the top of the screen), z towards the camera negative.
    // Setters only touch Unity when the value changes, so updating every payload costs nothing when nothing changed.
    // Colours go into rich text (<color>, <alpha>): the elements' Animators may own the vertex colour.
    public sealed class UiText
    {
        public readonly GameObject Go;
        public readonly TextMeshPro Tmp;
        private string _text;

        public UiText(Element element)
        {
            Go = element.gameObject;
            Tmp = element.GetComponentInChildren<TextMeshPro>(true);
            Tmp.richText = true;
            Tmp.enableWordWrapping = false;
            _text = Tmp.text;
        }

        public string Text => _text;

        public void Set(string text)
        {
            text = text ?? "";
            if (_text != text)
            {
                _text = text;
                Tmp.text = text;
            }
        }

        // The text's box, centred on (x, y), and how the text sits and shrinks in it (sizes are TextMeshPro font sizes).
        public UiText Place(float x, float y, float width, float height, float z = 0f)
        {
            Go.transform.localPosition = new Vector3(x, y, z);
            Tmp.rectTransform.sizeDelta = new Vector2(width, height);
            return this;
        }

        public UiText Style(TextAlignmentOptions align, float maxSize, float minSize = 0.6f)
        {
            Tmp.alignment = align;
            Tmp.enableAutoSizing = true;
            Tmp.fontSizeMax = maxSize;
            Tmp.fontSizeMin = Mathf.Min(minSize, maxSize);
            Tmp.overflowMode = TextOverflowModes.Ellipsis;
            return this;
        }

        public void Show(bool on)
        {
            if (Go.activeSelf != on)
            {
                Go.SetActive(on);
            }
        }
    }

    // Vanilla's panel backing (PanelElement's "Quad"), sized directly; its _Highlight is the coloured bottom stripe.
    public sealed class UiPanel
    {
        public readonly GameObject Go;
        private readonly PanelElement _element;
        private readonly Transform _quad;
        private Color _colour = new Color(-1f, 0f, 0f);

        public UiPanel(PanelElement element)
        {
            _element = element;
            Go = element.gameObject;
            _quad = element.GetComponentInChildren<MeshRenderer>(true).transform;
        }

        public void Place(float x, float y, float width, float height, float z = 0f)
        {
            Go.transform.localPosition = new Vector3(x, y, z);
            _quad.localPosition = Vector3.zero;
            _quad.localScale = new Vector3(width, height, 1f);
        }

        public void Colour(Color c)
        {
            if (c != _colour)
            {
                _colour = c;
                _element.SetColour(c);
            }
        }

        public void Show(bool on)
        {
            if (Go.activeSelf != on)
            {
                Go.SetActive(on);
            }
        }
    }

    // A rounded rectangle (a copy of a vanilla Shapes Rectangle), centred on its position.
    public sealed class UiRect
    {
        public readonly Shapes.Rectangle Shape;
        private readonly float _corner;
        private Color _colour = new Color(-1f, 0f, 0f);

        public UiRect(Shapes.Rectangle shape, float corner)
        {
            Shape = shape;
            _corner = corner;
            Shape.Type = Shapes.Rectangle.RectangleType.RoundedSolid;
            Shape.Pivot = Shapes.RectPivot.Center;
            Shape.CornerRadius = corner;
        }

        public void Place(float x, float y, float width, float height, float z)
        {
            Shape.transform.localPosition = new Vector3(x, y, z);
            if (!Mathf.Approximately(Shape.Width, width) || !Mathf.Approximately(Shape.Height, height))
            {
                Shape.Width = Mathf.Max(0f, width);
                Shape.Height = Mathf.Max(0f, height);
                // A corner larger than half the rectangle would bulge.
                Shape.CornerRadius = Mathf.Min(_corner, Mathf.Min(Shape.Width, Shape.Height) / 2f);
            }
        }

        public void Colour(Color c)
        {
            if (c != _colour)
            {
                _colour = c;
                Shape.Color = c;
            }
        }

        public void Show(bool on)
        {
            if (Shape.gameObject.activeSelf != on)
            {
                Shape.gameObject.SetActive(on);
            }
        }
    }
}
