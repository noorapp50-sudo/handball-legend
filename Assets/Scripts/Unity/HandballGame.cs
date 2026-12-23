using System.Collections.Generic;
using UnityEngine;
using Handball.Core;

namespace Handball.Unity
{
    /// <summary>
    /// Entry point. Boots itself in any scene (no manual wiring), builds the court from the IHF
    /// dimensions, creates the player views and drives the simulation with a fixed step.
    /// </summary>
    public sealed class HandballGame : MonoBehaviour
    {
        public MatchEngine Engine;
        public Transform BallView;
        public Camera Cam;

        private readonly Dictionary<Player, PlayerView> _views = new Dictionary<Player, PlayerView>();
        private float _accumulator;
        private float _celebrateTimer;
        private bool _humanMode;

        public static HandballGame Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindObjectOfType<HandballGame>() != null) return;
            var go = new GameObject("HandballGame");
            go.AddComponent<HandballGame>();
        }

        private void Awake()
        {
            Instance = this;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;

            CourtBuilder.Build();
            SetupLighting();
            Engine = new MatchEngine(20261223);
            Engine.StartMatch();
            CreatePlayerViews();
            CreateBall();
            CreateCamera();
            HudView.Create(this);
        }

        private void SetupLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.15f;
            sun.color = new Color(1f, 0.97f, 0.92f);
            sun.transform.rotation = Quaternion.Euler(52f, 38f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.45f, 0.5f);
        }

        private void CreatePlayerViews()
        {
            var root = new GameObject("Players").transform;
            foreach (var p in Engine.Home.Players)
                _views[p] = PlayerView.Create(p, root, new Color(0.10f, 0.35f, 0.75f), new Color(0.95f, 0.95f, 0.95f));
            foreach (var p in Engine.Away.Players)
                _views[p] = PlayerView.Create(p, root, new Color(0.80f, 0.15f, 0.15f), new Color(0.12f, 0.12f, 0.14f));

            foreach (var kv in _views) kv.Value.gameObject.SetActive(kv.Key.OnCourt);
        }

        private void CreateBall()
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Ball";
            ball.transform.localScale = Vector3.one * (HandballSpec.BallRadius * 2f);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = new Color(0.92f, 0.72f, 0.20f);
            ball.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(ball.GetComponent<Collider>());
            BallView = ball.transform;
        }

        private void CreateCamera()
        {
            var camGo = new GameObject("MatchCamera");
            Cam = camGo.AddComponent<Camera>();
            Cam.fieldOfView = 55f;
            Cam.transform.position = new Vector3(0f, 22f, -26f);
            Cam.transform.LookAt(new Vector3(0f, 0f, 0f));
            camGo.AddComponent<AudioListener>();
        }

        private void Update()
        {
            if (Engine == null) return;

            // fixed-step simulation, decoupled from frame rate
            _accumulator += Time.deltaTime;
            int steps = 0;
            while (_accumulator >= MatchEngine.Dt && steps < 6)
            {
                Engine.Tick();
                _accumulator -= MatchEngine.Dt;
                steps++;
            }
            if (Engine.State.Phase == MatchPhase.HalfTime && _celebrateTimer <= 0f)
            {
                _celebrateTimer = 3f;
            }

            SyncViews();
            UpdateCamera();

            if (Input.GetKeyDown(KeyCode.Space)) HudView.Instance?.PressShoot();
            if (Input.GetKeyDown(KeyCode.E)) HudView.Instance?.PressPass();
            if (Input.GetKeyDown(KeyCode.Q)) HudView.Instance?.PressTackle();
        }

        private void SyncViews()
        {
            foreach (var kv in _views)
            {
                var view = kv.Value;
                bool visible = kv.Key.OnCourt && !kv.Key.IsDisqualified;
                if (view.gameObject.activeSelf != visible) view.gameObject.SetActive(visible);
                if (visible) view.Sync(Time.deltaTime);
            }

            if (BallView != null)
            {
                Vec3 p = Engine.Ball.Position;
                BallView.position = new Vector3(p.X, p.Y, p.Z);
            }
        }

        private void UpdateCamera()
        {
            if (Cam == null) return;
            Vec3 b = Engine.Ball.Position;
            Vector3 target = new Vector3(b.X * 0.35f, 0f, b.Z * 0.5f);
            Vector3 wanted = target + new Vector3(0f, 19f, -24f);
            Cam.transform.position = Vector3.Lerp(Cam.transform.position, wanted, Time.deltaTime * 2.2f);
            Cam.transform.LookAt(target + new Vector3(0f, 0.6f, 0f));
        }

        // ------------------------------------------------------------------ HUD hooks
        public void ToggleHumanMode(bool on)
        {
            _humanMode = on;
            if (on)
            {
                Engine.HumanTeam = Engine.Home;
                foreach (var p in Engine.Home.OnCourtPlayers())
                {
                    if (!p.IsGoalkeeper) { Engine.HumanControlled = p; break; }
                }
            }
            else
            {
                Engine.HumanTeam = null;
                Engine.HumanControlled = null;
            }
        }

        public bool HumanMode => _humanMode;

        public void FeedHumanInput(Vector2 stick, bool sprint, bool shootHeld)
        {
            if (Engine == null) return;
            Engine.Input.Move = new Vec3(stick.x, 0f, stick.y);
            Engine.Input.Sprint = sprint;
            Engine.Input.ShootHeld = shootHeld;
        }

        public void PressPass() { if (Engine != null) Engine.Input.PassPressed = true; }
        public void PressTackle() { if (Engine != null) Engine.Input.TacklePressed = true; }
    }
}
