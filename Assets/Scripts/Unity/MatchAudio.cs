using UnityEngine;

namespace Handball.Unity
{
    /// <summary>
    /// The hall's sound, generated in code so the build needs no audio files: a crowd bed, the referee's
    /// whistle, the roar after a goal and the thump of the ball on the floor. Every clip is synthesised
    /// from a seeded noise/tone generator, so the same build always sounds the same.
    /// </summary>
    public sealed class MatchAudio : MonoBehaviour
    {
        private AudioSource _crowd;
        private AudioSource _effects;
        private AudioClip _whistle, _roar, _thump;
        private float _roarTimer;

        public static MatchAudio Create(Transform parent)
        {
            var go = new GameObject("MatchAudio");
            go.transform.SetParent(parent, false);
            var audio = go.AddComponent<MatchAudio>();
            audio.Build();
            return audio;
        }

        private void Build()
        {
            _crowd = gameObject.AddComponent<AudioSource>();
            _effects = gameObject.AddComponent<AudioSource>();
            _effects.volume = 0.85f;

            _crowd.clip = MakeCrowd(4f);
            _crowd.loop = true;
            _crowd.volume = 0.35f;
            _crowd.Play();

            _whistle = MakeWhistle();
            _roar = MakeRoar();
            _thump = MakeThump();
        }

        private static AudioClip FromSamples(string name, float[] data, int rate)
        {
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float Noise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / (float)0x7FFFFF - 1f;
        }

        /// <summary>Four seconds of crowd: filtered noise with a slow swell, looping seamlessly enough.</summary>
        private static AudioClip MakeCrowd(float seconds)
        {
            const int rate = 22050;
            int n = (int)(seconds * rate);
            var data = new float[n];
            uint state = 0x9E3779B9u;
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float raw = Noise(ref state);
                lp += (raw - lp) * 0.06f;      // two-pole low pass: murmur, not hiss
                lp2 += (lp - lp2) * 0.05f;
                float swell = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * i / (float)n);
                data[i] = lp2 * 2.2f * swell * 0.5f;
            }
            return FromSamples("crowd", data, rate);
        }

        /// <summary>The referee's whistle: a 3.1 kHz tone with a fast trill and a hard attack.</summary>
        private static AudioClip MakeWhistle()
        {
            const int rate = 22050;
            int n = (int)(0.55f * rate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((0.55f - t) / 0.08f);
                float trill = 1f + 0.05f * Mathf.Sin(2f * Mathf.PI * 28f * t);
                float tone = Mathf.Sin(2f * Mathf.PI * 3100f * trill * t);
                float air = Mathf.Sin(2f * Mathf.PI * 6200f * t) * 0.15f;
                data[i] = (tone + air) * env * 0.42f;
            }
            return FromSamples("whistle", data, rate);
        }

        /// <summary>The roar: a noise swell that rises fast and falls over a second and a half.</summary>
        private static AudioClip MakeRoar()
        {
            const int rate = 22050;
            int n = (int)(1.8f * rate);
            var data = new float[n];
            uint state = 0x1234567u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float raw = Noise(ref state);
                lp += (raw - lp) * 0.10f;
                float env = Mathf.Clamp01(t / 0.12f) * Mathf.Clamp01((1.8f - t) / 1.3f);
                data[i] = lp * 1.6f * env * 0.6f;
            }
            return FromSamples("roar", data, rate);
        }

        /// <summary>A ball on the floor: a short low thump.</summary>
        private static AudioClip MakeThump()
        {
            const int rate = 22050;
            int n = (int)(0.12f * rate);
            var data = new float[n];
            uint state = 0x77u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Exp(-t * 34f);
                float body = Mathf.Sin(2f * Mathf.PI * 120f * t);
                data[i] = (body + Noise(ref state) * 0.3f) * env * 0.5f;
            }
            return FromSamples("thump", data, rate);
        }

        public void Whistle() { if (_effects != null) _effects.PlayOneShot(_whistle, 0.8f); }

        public void Goal()
        {
            if (_effects == null) return;
            _effects.PlayOneShot(_roar, 1f);
            _roarTimer = 2.2f;
        }

        public void Thump() { if (_effects != null) _effects.PlayOneShot(_thump, 0.5f); }

        /// <summary>The crowd lifts for a moment when a shot goes up.</summary>
        public void CrowdSwell() { _roarTimer = Mathf.Max(_roarTimer, 0.7f); }

        private void Update()
        {
            // the crowd quietens down again after the roar
            if (_roarTimer > 0f)
            {
                _roarTimer -= Time.deltaTime;
                if (_crowd != null) _crowd.volume = 0.35f + 0.35f * Mathf.Clamp01(_roarTimer / 2.2f);
            }
            else if (_crowd != null && _crowd.volume > 0.35f)
            {
                _crowd.volume = 0.35f;
            }
        }
    }
}
