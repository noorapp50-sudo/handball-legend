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

            var bg = go.AddComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0.14f);

            var stick = go.AddComponent<TouchStick>();
            stick._area = rt;
            stick._radius = size * 0.4f;

            var knobGo = new GameObject("Knob");
            knobGo.transform.SetParent(go.transform, false);
            var krt = knobGo.AddComponent<RectTransform>();
            krt.anchorMin = new Vector2(0.5f, 0.5f);
            krt.anchorMax = new Vector2(0.5f, 0.5f);
            krt.pivot = new Vector2(0.5f, 0.5f);
            krt.anchoredPosition = Vector2.zero;
            krt.sizeDelta = new Vector2(size * 0.42f, size * 0.42f);
            var knob = knobGo.AddComponent<Image>();
            knob.color = new Color(1f, 1f, 1f, 0.55f);
            stick._knob = krt;

            return stick;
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
