using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Handball.Unity
{
    /// <summary>On-screen thumb stick for movement on a phone.</summary>
    public sealed class TouchStick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Vector2 Value { get; private set; }

        private RectTransform _area;
        private RectTransform _knob;
        private float _radius = 90f;

        public static TouchStick Create(Transform parent, Vector2 anchor, Vector2 offset, float size, Font font)
        {
            var go = new GameObject("TouchStick");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(size, size);

            // a real thumb stick: a soft ring, a recessed well, and a knob with a shadow under it. The old
            // version was two plain white squares, which read as a placeholder.
            Sprite circle = CircleSprite();
            var ring = go.AddComponent<Image>();
            ring.sprite = circle;
            ring.type = Image.Type.Simple;
            ring.color = new Color(0.80f, 0.88f, 1f, 0.42f);

            var wellGo = new GameObject("Well");
            wellGo.transform.SetParent(go.transform, false);
            var wrt = wellGo.AddComponent<RectTransform>();
            wrt.anchorMin = new Vector2(0.5f, 0.5f);
            wrt.anchorMax = new Vector2(0.5f, 0.5f);
            wrt.pivot = new Vector2(0.5f, 0.5f);
            wrt.anchoredPosition = Vector2.zero;
            wrt.sizeDelta = new Vector2(size * 0.88f, size * 0.88f);
            var well = wellGo.AddComponent<Image>();
            well.sprite = circle;
            well.type = Image.Type.Simple;
            well.color = new Color(0.06f, 0.10f, 0.18f, 0.42f);

            var stick = go.AddComponent<TouchStick>();
            stick._area = rt;
            stick._radius = size * 0.4f;

            var shadowGo = new GameObject("KnobShadow");
            shadowGo.transform.SetParent(go.transform, false);
            var srt = shadowGo.AddComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.5f, 0.5f);
            srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = new Vector2(0f, -7f);
            srt.sizeDelta = new Vector2(size * 0.44f, size * 0.44f);
            var shadow = shadowGo.AddComponent<Image>();
            shadow.sprite = circle;
            shadow.type = Image.Type.Simple;
            shadow.color = new Color(0f, 0f, 0f, 0.30f);

            var knobGo = new GameObject("Knob");
            knobGo.transform.SetParent(go.transform, false);
            var krt = knobGo.AddComponent<RectTransform>();
            krt.anchorMin = new Vector2(0.5f, 0.5f);
            krt.anchorMax = new Vector2(0.5f, 0.5f);
            krt.pivot = new Vector2(0.5f, 0.5f);
            krt.anchoredPosition = Vector2.zero;
            krt.sizeDelta = new Vector2(size * 0.42f, size * 0.42f);
            var knob = knobGo.AddComponent<Image>();
            knob.sprite = circle;
            knob.type = Image.Type.Simple;
            knob.color = new Color(0.92f, 0.96f, 1f, 0.88f);
            stick._knob = krt;

            return stick;
        }

        /// <summary>A soft-edged circle, generated once, so the stick needs no imported art.</summary>
        private static Sprite _circle;
        private static Sprite CircleSprite()
        {
            if (_circle != null) return _circle;
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float c = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01((1f - d) * n * 0.5f);   // one pixel of antialiasing
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _circle = Sprite.Create(tex, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f));
            return _circle;
        }

        public void OnPointerDown(PointerEventData eventData) { UpdateValue(eventData); }
        public void OnDrag(PointerEventData eventData) { UpdateValue(eventData); }

        public void OnPointerUp(PointerEventData eventData)
        {
            Value = Vector2.zero;
            if (_knob != null) _knob.anchoredPosition = Vector2.zero;
        }

        private void UpdateValue(PointerEventData eventData)
        {
            if (_area == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_area, eventData.position, eventData.pressEventCamera, out local))
                return;

            float magnitude = local.magnitude;
            if (magnitude > _radius) local = local / magnitude * _radius;
            if (_knob != null) _knob.anchoredPosition = local;
            Value = local / _radius;
        }
    }
}
