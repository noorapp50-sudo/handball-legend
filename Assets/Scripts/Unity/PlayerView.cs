using UnityEngine;
using Handball.Core;

namespace Handball.Unity
{
    /// <summary>
    /// Visual rig for one player: a properly proportioned body built from primitives with a procedural
    /// run / shuffle / throw / block cycle driven by the simulation state.
    /// </summary>
    public sealed class PlayerView : MonoBehaviour
    {
        public Player Model;

        private Transform _torso, _head, _armL, _armR, _legL, _legR, _hips;
        private float _phase;
        private float _armSwing;
        private Material _shirt, _skin, _shorts;

        public static PlayerView Create(Player model, Transform parent, Color shirt, Color shorts)
        {
            var go = new GameObject("Player " + model.Number + " " + model.Role);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<PlayerView>();
            view.Model = model;
            view.Build(shirt, shorts);
            return view;
        }

        private void Build(Color shirtColor, Color shortsColor)
        {
            _shirt = Mat(shirtColor);
            _skin = Mat(new Color(0.78f, 0.60f, 0.47f));
            _shorts = Mat(shortsColor);

            _hips = Bone(transform, "Hips", new Vector3(0f, 0.95f, 0f), new Vector3(0.30f, 0.22f, 0.20f), _shorts);
            _torso = Bone(_hips, "Torso", new Vector3(0f, 0.33f, 0f), new Vector3(0.42f, 0.60f, 0.24f), _shirt);
            _head = Bone(_torso, "Head", new Vector3(0f, 0.42f, 0f), new Vector3(0.22f, 0.24f, 0.22f), _skin);

            _armL = Bone(_torso, "ArmL", new Vector3(0f, 0.24f, -0.28f), new Vector3(0.11f, 0.62f, 0.11f), _skin);
            _armR = Bone(_torso, "ArmR", new Vector3(0f, 0.24f, 0.28f), new Vector3(0.11f, 0.62f, 0.11f), _skin);

            _legL = Bone(_hips, "LegL", new Vector3(0f, -0.42f, -0.11f), new Vector3(0.14f, 0.86f, 0.14f), _skin);
            _legR = Bone(_hips, "LegR", new Vector3(0f, -0.42f, 0.11f), new Vector3(0.14f, 0.86f, 0.14f), _skin);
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

        private static Transform Bone(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(go.GetComponent<Collider>());
            return go.transform;
        }

        /// <summary>Called every frame after the simulation step.</summary>
        public void Sync(float dt)
        {
            if (Model == null) return;
            transform.position = new Vector3(Model.Position.X, 0f, Model.Position.Z);
            transform.rotation = Quaternion.Euler(0f, -Model.Facing * Mathf.Rad2Deg + 90f, 0f);

            float speed = Model.Velocity.LengthXZ;
            bool running = speed > 0.4f;
            _phase += dt * (4f + speed * 1.6f);

            float swing = running ? Mathf.Sin(_phase) * Mathf.Clamp(speed / 8f, 0.2f, 1f) * 38f : 0f;
            float armTarget = swing;

            switch (Model.State)
            {
                case PlayerState.WindUp:
                    _armSwing = Mathf.Lerp(_armSwing, -95f, dt * 10f);
                    break;
                case PlayerState.Blocking:
                    _armSwing = Mathf.Lerp(_armSwing, -165f, dt * 8f);
                    break;
                case PlayerState.Carry:
                case PlayerState.Dribble:
                    _armSwing = Mathf.Lerp(_armSwing, -35f, dt * 6f);
                    break;
                default:
                    _armSwing = Mathf.Lerp(_armSwing, armTarget, dt * 8f);
                    break;
            }

            if (_legL != null)
            {
                _legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
                _legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            }
            if (_armL != null)
            {
                _armL.localRotation = Quaternion.Euler(-_armSwing, 0f, 0f);
                _armR.localRotation = Quaternion.Euler(_armSwing * 0.9f, 0f, 0f);
            }
            if (_torso != null)
            {
                float lean = running ? Mathf.Clamp(speed * 1.2f, 0f, 12f) : 0f;
                _torso.localRotation = Quaternion.Euler(lean, 0f, 0f);
            }
        }
    }
}
