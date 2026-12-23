using UnityEngine;
using Handball.Core;

namespace Handball.Unity
{
    /// <summary>One of the two referees: a figure in the referee kit that follows the engine's referee.</summary>
    public sealed class RefereeView : MonoBehaviour
    {
        public Referee Model;

        private Transform _torso, _head, _legL, _legR, _armL, _armR;
        private float _phase;
        private float _signalTimer;   // arm up while a decision is being signalled
        private HandSignal _signal = HandSignal.None;
        private HandSignal _queued = HandSignal.None;
        private float _queuedDuration;
        private float _signalPhase;
        private Transform _cardYellow, _cardRed;

        public static RefereeView Create(Referee model, Transform parent, int index)
        {
            var go = new GameObject("Referee " + index);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<RefereeView>();
            view.Model = model;
            view.Build(index);
            return view;
        }

        private static Material Mat(Color c)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Diffuse");
            var m = new Material(shader);
            m.color = c;
            return m;
        }

        private static Transform Part(Transform parent, PrimitiveType shape, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(go.GetComponent<Collider>());
            return go.transform;
        }

        private void Build(int index)
        {
            // the pair wear the same uniform (rule: both referees dress alike) but they are two different men:
            // different heights and builds, and the second is a little shorter and heavier
            Material kit = Mat(new Color(0.08f, 0.08f, 0.10f));      // referee black
            Material trim = Mat(new Color(0.95f, 0.80f, 0.10f));     // referee yellow
            Material shorts = Mat(new Color(0.06f, 0.06f, 0.08f));
            Material sock = Mat(new Color(0.10f, 0.10f, 0.12f));
            Material shoe = Mat(new Color(0.05f, 0.05f, 0.06f));
            Material hair = Mat(index == 0 ? new Color(0.10f, 0.08f, 0.07f) : new Color(0.28f, 0.22f, 0.16f));

            float[] tones = { 0.72f, 0.50f, 0.38f };
            float tone = tones[index % tones.Length];
            Material skin = Mat(new Color(0.35f + tone * 0.55f, 0.26f + tone * 0.42f, 0.20f + tone * 0.34f));

            float build = index == 0 ? 1f : 1.06f;
            float height = index == 0 ? 1f : 0.965f;
            transform.localScale = new Vector3(build, height, build);

            _torso = Part(transform, PrimitiveType.Capsule, "Torso", new Vector3(0f, 1.22f, 0f), new Vector3(0.38f, 0.30f, 0.24f), kit);
            Part(_torso, PrimitiveType.Cube, "Stripe", new Vector3(0f, 0.10f, 0f), new Vector3(0.40f, 0.12f, 0.26f), trim);
            Part(transform, PrimitiveType.Cube, "Shorts", new Vector3(0f, 0.94f, 0f), new Vector3(0.34f, 0.24f, 0.26f), shorts);

            _head = Part(transform, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.68f, 0f), new Vector3(0.20f, 0.23f, 0.20f), skin);
            Part(_head, PrimitiveType.Sphere, "Hair", new Vector3(0f, 0.06f, 0f), new Vector3(1.03f, 0.70f, 1.03f), hair);
            Part(_head, PrimitiveType.Cube, "Brow", new Vector3(0.082f, 0.045f, 0f), new Vector3(0.04f, 0.02f, 0.15f), hair);
            for (int e = -1; e <= 1; e += 2)
                Part(_head, PrimitiveType.Sphere, "Eye" + e, new Vector3(0.086f, 0.012f, e * 0.046f),
                    new Vector3(0.05f, 0.030f, 0.030f), Mat(new Color(0.10f, 0.09f, 0.09f)));
            Part(_head, PrimitiveType.Cube, "Nose", new Vector3(0.094f, -0.012f, 0f), new Vector3(0.05f, 0.05f, 0.033f), skin);

            _armL = Part(_torso, PrimitiveType.Capsule, "ArmL", new Vector3(0f, -0.05f, -0.24f), new Vector3(0.10f, 0.26f, 0.10f), kit);
            _armR = Part(_torso, PrimitiveType.Capsule, "ArmR", new Vector3(0f, -0.05f, 0.24f), new Vector3(0.10f, 0.26f, 0.10f), kit);
            // the whistle hand
            Part(_armR, PrimitiveType.Cube, "Whistle", new Vector3(0f, -0.28f, 0f), new Vector3(0.05f, 0.05f, 0.09f), trim);

            _legL = Part(transform, PrimitiveType.Capsule, "LegL", new Vector3(0f, 0.52f, -0.10f), new Vector3(0.13f, 0.30f, 0.13f), shorts);
            _legR = Part(transform, PrimitiveType.Capsule, "LegR", new Vector3(0f, 0.52f, 0.10f), new Vector3(0.13f, 0.30f, 0.13f), shorts);
            Part(_legL, PrimitiveType.Capsule, "SockL", new Vector3(0f, -0.22f, 0f), new Vector3(0.11f, 0.16f, 0.11f), sock);
            Part(_legR, PrimitiveType.Capsule, "SockR", new Vector3(0f, -0.22f, 0f), new Vector3(0.11f, 0.16f, 0.11f), sock);
            // the cards, hidden until they are shown
            _cardYellow = Part(_armR, PrimitiveType.Cube, "CardYellow", new Vector3(0.02f, -0.34f, 0f), new Vector3(0.11f, 0.16f, 0.01f),
                Mat(new Color(0.95f, 0.82f, 0.15f)));
            _cardRed = Part(_armR, PrimitiveType.Cube, "CardRed", new Vector3(0.02f, -0.34f, 0f), new Vector3(0.11f, 0.16f, 0.01f),
                Mat(new Color(0.80f, 0.12f, 0.10f)));
            if (_cardYellow != null) _cardYellow.gameObject.SetActive(false);
            if (_cardRed != null) _cardRed.gameObject.SetActive(false);

            Part(_legL, PrimitiveType.Cube, "ShoeL", new Vector3(0.05f, -0.34f, 0f), new Vector3(0.24f, 0.08f, 0.11f), shoe);
            Part(_legR, PrimitiveType.Cube, "ShoeR", new Vector3(0.05f, -0.34f, 0f), new Vector3(0.24f, 0.08f, 0.11f), shoe);
        }

        /// <summary>Plays an IHF hand signal, then its follow-up (a card is followed by pointing at the table).</summary>
        public void Signal(HandSignal signal, float hold)
        {
            if (signal == HandSignal.None) return;
            _signal = signal;
            _signalTimer = hold;
            _signalPhase = 0f;
            HandSignal next = RefereeSignals.FollowUp(signal);
            _queued = next;
            _queuedDuration = next != HandSignal.None ? RefereeSignals.ShortHold : 0f;
        }

        /// <summary>Poses the arms for each signal. Called every frame while a signal is held.</summary>
        private void ApplyPose(HandSignal signal, float phase)
        {
            if (_armL == null || _armR == null) return;

            float lx = 0f, lz = 0f, rx = 0f, rz = 0f, yaw = 0f;
            bool yellow = false, red = false;

            switch (signal)
            {
                case HandSignal.ThrowOff:
                    rx = -100f; lx = 10f; break;

                case HandSignal.Goal:
                    lx = -170f; rx = -170f; break;

                case HandSignal.SevenMetre:
                    rx = -140f; lx = -10f; break;

                case HandSignal.TimeOut:
                case HandSignal.TimeOutCall:
                    lx = -5f; lz = 90f; rx = -5f; rz = -90f; break;

                case HandSignal.TwoMinutes:
                    rx = -165f; lx = -165f; break;

                case HandSignal.Disqualification:
                    rx = -170f; red = true; break;

                case HandSignal.Warning:
                    rx = -170f; yellow = true; break;

                case HandSignal.ReportToDelegate:
                    rx = -85f; rz = -25f; yaw = 22f; break;

                case HandSignal.FreeThrow:
                    rx = -95f; lx = 5f; break;

                case HandSignal.ThrowIn:
                    rx = -80f; rz = -15f; break;

                case HandSignal.GoalkeeperThrow:
                    rx = 35f; break;

                case HandSignal.PassivePlay:
                    // arm up and a slow count with the free hand
                    rx = -155f; lx = -30f - 25f * Mathf.Abs(Mathf.Sin(phase * 2.2f)); break;

                case HandSignal.GoalAreaEntry:
                    rx = -15f; rz = -10f; break;

                case HandSignal.DoubleDribble:
                    // the patting motion of a double dribble
                    rx = -55f - 22f * Mathf.Abs(Mathf.Sin(phase * 7f)); break;

                case HandSignal.Holding:
                    rx = -70f; rz = -40f; lx = -60f; lz = 35f; break;

                case HandSignal.Blocking:
                    lx = -20f; lz = -65f; rx = -20f; rz = 65f; break;

                case HandSignal.OffensiveFoul:
                    rx = -160f; lx = -90f; break;

                case HandSignal.Distance:
                    rx = -168f; break;
            }

            _armR.localRotation = Quaternion.Euler(rx, 0f, rz);
            _armL.localRotation = Quaternion.Euler(lx, 0f, lz);
            if (_torso != null) _torso.localRotation = Quaternion.Euler(0f, yaw, 0f);

            if (_cardYellow != null && _cardYellow.gameObject.activeSelf != yellow) _cardYellow.gameObject.SetActive(yellow);
            if (_cardRed != null && _cardRed.gameObject.activeSelf != red) _cardRed.gameObject.SetActive(red);
        }

        public void Sync(float dt)
        {
            if (Model == null) return;
            Vector3 target = new Vector3(Model.Position.X, 0f, Model.Position.Z);
            float speed = (target - transform.position).magnitude / Mathf.Max(dt, 0.001f);
            transform.position = Vector3.Lerp(transform.position, target, Mathf.Clamp01(dt * 6f));
            transform.rotation = Quaternion.Euler(0f, -Model.Facing * Mathf.Rad2Deg + 90f, 0f);

            _phase += dt * (3f + Mathf.Min(speed, 8f) * 1.6f);
            float swing = Mathf.Sin(_phase) * Mathf.Clamp(speed / 6f, 0f, 1f) * 34f;
            if (_legL != null)
            {
                _legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
                _legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                _armL.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, 0f);

                // the arm animation belongs to the signal while one is being given
                if (_signalTimer > 0f)
                {
                    _signalTimer -= dt;
                    _signalPhase += dt;
                    ApplyPose(_signal, _signalPhase);

                    if (_signalTimer <= 0f && _queued != HandSignal.None)
                    {
                        _signal = _queued;
                        _queued = HandSignal.None;
                        _signalTimer = _queuedDuration;
                        _signalPhase = 0f;
                    }
                }
                else
                {
                    if (_torso != null) _torso.localRotation = Quaternion.identity;
                    if (_cardYellow != null && _cardYellow.gameObject.activeSelf) _cardYellow.gameObject.SetActive(false);
                    if (_cardRed != null && _cardRed.gameObject.activeSelf) _cardRed.gameObject.SetActive(false);
                    _armR.localRotation = Quaternion.Euler(swing * 0.7f, 0f, 0f);
                    _armL.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, 0f);
                }
            }
        }
    }
}
