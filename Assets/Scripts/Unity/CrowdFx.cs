using System.Collections.Generic;
using UnityEngine;

namespace Handball.Unity
{
    /// <summary>
    /// The crowd reacts: after a goal the stand bobs and sways for a couple of seconds, then settles.
    /// The spectators themselves are static geometry, so this only moves their transforms.
    /// </summary>
    public sealed class CrowdFx : MonoBehaviour
    {
        public static CrowdFx Instance { get; private set; }

        private readonly List<Vector3> _basePositions = new List<Vector3>();
        private float _timer;
        private float _phase;

        public static CrowdFx Create(Transform parent)
        {
            var go = new GameObject("CrowdFx");
            go.transform.SetParent(parent, false);
            var fx = go.AddComponent<CrowdFx>();
            Instance = fx;
            fx.Capture();
            return fx;
        }

        private void Capture()
        {
            _basePositions.Clear();
            foreach (var t in CourtBuilder.Crowd)
                _basePositions.Add(t != null ? t.position : Vector3.zero);
        }

        public void Celebrate(float seconds = 2.6f)
        {
            if (_basePositions.Count != CourtBuilder.Crowd.Count) Capture();
            _timer = seconds;
        }

        private void Update()
        {
            if (_timer <= 0f) return;
            _timer -= Time.deltaTime;
            _phase += Time.deltaTime * 11f;

            int n = _basePositions.Count < CourtBuilder.Crowd.Count ? _basePositions.Count : CourtBuilder.Crowd.Count;
            for (int i = 0; i < n; i++)
            {
                var t = CourtBuilder.Crowd[i];
                if (t == null) continue;
                // a per-seat phase offset so the stand ripples instead of bouncing as one block
                float offset = (i % 17) * 0.37f;
                float lift = Mathf.Max(0f, Mathf.Sin(_phase + offset)) * 0.18f;
                Vector3 b = _basePositions[i];
                t.position = new Vector3(b.x, b.y + lift, b.z);
            }

            if (_timer <= 0f)
            {
                for (int i = 0; i < n; i++)
                {
                    var t = CourtBuilder.Crowd[i];
                    if (t != null) t.position = _basePositions[i];
                }
            }
        }
    }
}
