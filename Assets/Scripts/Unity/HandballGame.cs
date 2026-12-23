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
        private readonly List<RefereeView> _refereeViews = new List<RefereeView>();
        private MatchAudio _audio;
        private CrowdFx _crowd;
        private int _lastAudioEvent;
        // a player who has just been suspended or substituted walks to the bench instead of vanishing
        private readonly Dictionary<Player, float> _exitTimers = new Dictionary<Player, float>();
        private float _accumulator;
        private float _celebrateTimer;
        private bool _humanMode;
        private readonly PlayerModelLibrary _models = new PlayerModelLibrary();
        // Only the bodies whose kit splits cleanly: shirt, shorts, bare legs and bare forearms. 14 keeps his
        // long grey sleeves and 19 is in a thobe, so neither is on the roster.
        private static readonly string[] BodyFiles =
        {
            "Male_Adult_01.glb", "Male_Adult_04.glb", "Male_Adult_06.glb",
            "Male_Adult_09.glb", "Male_Adult_11.glb", "Male_Adult_16.glb",
        };

        public static HandballGame Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindObjectOfType<HandballGame>() != null) return;
            var go = new GameObject("HandballGame");
            go.AddComponent<HandballGame>();
        }

        // If anything throws while the match is being built the screen would just stay black, and a
        // black screen tells nobody why. The error is kept and painted over the game instead.
        private static string _bootError;
        private static string _bootStage = "start";
        private GUIStyle _errorStyle;

        private void Awake()
        {
            try
            {
                BuildScene();
            }
            catch (System.Exception e)
            {
                _bootError = e.ToString();
                Debug.LogError("boot failed: " + _bootError);
            }
        }

        private void OnGUI()
        {
            // F1: what the camera asked for and what the hall allowed. If the two numbers differ the clamp
            // is doing its job; if they are equal on a frame that shows a grey wall, the cast is missing.
            if (_camDebug)
            {
                if (_camStyle == null)
                {
                    _camStyle = new GUIStyle(GUI.skin.label) { fontSize = 18 };
                    _camStyle.normal.textColor = Color.white;
                }
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(new Rect(8f, 8f, 700f, 148f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                Vector3 cp = Cam != null ? Cam.transform.position : Vector3.zero;
                GUI.Label(new Rect(14f, 10f, 690f, 140f),
                    "CAM mode " + CameraMode + " -> shot " + _camResolved +
                    "   wanted " + _camWanted.ToString("0.0") + " m   actual " + _camActual.ToString("0.0") + " m\n" +
                    "pos " + cp.x.ToString("0.0") + " " + cp.y.ToString("0.0") + " " + cp.z.ToString("0.0") +
                    "   colliders " + _camColliders + "\n" +
                    _camCast + "\n" + _camInside + "\n" + _camNear, _camStyle);
            }

            if (string.IsNullOrEmpty(_bootError))
            {
                return;
            }
            if (_errorStyle == null)
            {
                _errorStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, wordWrap = true };
                _errorStyle.normal.textColor = Color.white;
            }
            GUI.color = new Color(0.6f, 0f, 0f, 0.92f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(24f, 24f, Screen.width - 48f, Screen.height - 48f), "BOOT ERROR at stage '" + _bootStage + "'\n\n" + _bootError, _errorStyle);
        }

        private void BuildScene()
        {
            Instance = this;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;   // a match should not dim the phone

            _bootStage = "court";
            CourtBuilder.Build();
            _bootStage = "lighting";
            SetupLighting();
            Engine = new MatchEngine(20261223);
            _bootStage = "engine";
            Engine.StartMatch();
            _bootStage = "players";
            CreatePlayerViews();
            _bootStage = "referees";
            CreateRefereeViews();
            _bootStage = "ball";
            CreateBall();
            _audio = MatchAudio.Create(transform);
            _audio.SetVolume(MatchAudio.SavedVolume);
            _crowd = CrowdFx.Create(transform);
            _bootStage = "camera";
            CreateCamera();
            _bootStage = "hud";
            HudView.Create(this);
            _bootStage = "ready";
            StartCoroutine(LoadBodies());
        }

        private void SetupLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.75f;
            sun.color = new Color(1f, 0.97f, 0.92f);
            sun.transform.rotation = Quaternion.Euler(52f, 38f, 0f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;
            sun.shadowBias = 0.02f;
            sun.shadowNormalBias = 0.25f;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 55f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.68f, 0.72f, 0.78f);
            RenderSettings.ambientIntensity = 1.15f;
            RenderSettings.reflectionIntensity = 0.35f;

            // The lower bowl read as a black band: the stands shade themselves from the sun and flat
            // ambient alone does not lift a dark seat or the hall shell behind them. Four shadowless
            // fills hang over the corners of the bowl and wash the seating without touching the court.
            float fillX = HandballSpec.HalfLength + 6.5f, fillZ = HandballSpec.HalfWidth + 6.5f;
            for (int i = 0; i < 4; i++)
            {
                var fill = new GameObject("BowlFill" + i).AddComponent<Light>();
                fill.type = LightType.Point;
                fill.range = 46f;
                fill.intensity = 2.6f;
                fill.color = new Color(0.92f, 0.94f, 1f);
                fill.shadows = LightShadows.None;
                fill.transform.position = new Vector3(
                    (i < 2) ? -fillX : fillX, 8.4f, (i % 2 == 0) ? -fillZ : fillZ);
            }
        }

        private void CreatePlayerViews()
        {
            var root = new GameObject("Players").transform;
            // Rule 4:1 - the goalkeepers wear a colour that stands apart from both teams and from each other
            Color homeShirt = new Color(0.10f, 0.35f, 0.75f), homeShorts = new Color(0.95f, 0.95f, 0.95f);
            Color awayShirt = new Color(0.80f, 0.15f, 0.15f), awayShorts = new Color(0.12f, 0.12f, 0.14f);
            Color homeKeeper = new Color(0.95f, 0.80f, 0.10f), homeKeeperShorts = new Color(0.10f, 0.10f, 0.12f);
            Color awayKeeper = new Color(0.10f, 0.55f, 0.35f), awayKeeperShorts = new Color(0.10f, 0.10f, 0.12f);

            foreach (var p in Engine.Home.Players)
                _views[p] = PlayerView.Create(p, root,
                    p.IsGoalkeeper ? homeKeeper : homeShirt,
                    p.IsGoalkeeper ? homeKeeperShorts : homeShorts);
            foreach (var p in Engine.Away.Players)
                _views[p] = PlayerView.Create(p, root,
                    p.IsGoalkeeper ? awayKeeper : awayShirt,
                    p.IsGoalkeeper ? awayKeeperShorts : awayShorts);

            foreach (var kv in _views) kv.Value.gameObject.SetActive(kv.Key.OnCourt);
            if (_models.Loaded) AttachBodies();
        }

        /// <summary>
        /// Loads the rigged bodies that ship in StreamingAssets and puts one on every player. Each player
        /// keeps his own body for the whole match, so the two teams never share a face.
        /// </summary>
        private System.Collections.IEnumerator LoadBodies()
        {
            Shader shader = MatchShader.Lit;
            yield return _models.LoadAll(this, BodyFiles, shader);
            if (_models.Loaded) AttachBodies();
            else Debug.LogWarning("no player bodies loaded: " + _models.Error);
        }

        private void AttachBodies()
        {
            int i = 0;
            foreach (var kv in _views)
            {
                string file = BodyFiles[Mathf.Abs(kv.Key.Id + i) % BodyFiles.Length];
                if (_models.Templates.TryGetValue(file, out GameObject template))
                {
                    float scale = kv.Key.Height > 0.5f ? kv.Key.Height / 1.90f : 1f;
                    kv.Value.AttachModel(template, scale, kv.Value.ShirtColor, kv.Value.ShortsColor);
                }
                i++;
            }
        }

        private void CreateRefereeViews()
        {
            var root = new GameObject("Referees").transform;
            for (int i = 0; i < Engine.Referees.Length; i++)
                _refereeViews.Add(RefereeView.Create(Engine.Referees[i], root, i));
        }

        private void CreateBall()
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Ball";
            ball.transform.localScale = Vector3.one * (HandballSpec.BallRadius * 2f);
            var mat = new Material(MatchShader.Lit);
            mat.color = new Color(0.92f, 0.72f, 0.20f);

            // the ball's panel texture, if the art shipped with the build
            Texture2D ballTex = null;
            try { ballTex = Resources.Load<Texture2D>("Art/ball-tex"); } catch { }
            if (ballTex != null)
            {
                mat.mainTexture = ballTex;
                mat.color = Color.white;
            }
            ball.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(ball.GetComponent<Collider>());
            BallView = ball.transform;
        }

        private void CreateCamera()
        {
            var camGo = new GameObject("MatchCamera");
            Cam = camGo.AddComponent<Camera>();
            Cam.fieldOfView = 55f;
            // inside the hall and under the roof, so the first frame the menu sits over is the arena and
            // not the outside of the stands
            Cam.transform.position = new Vector3(0f, 11.5f, -18f);
            Cam.transform.LookAt(new Vector3(0f, 0f, 0f));
            camGo.AddComponent<AudioListener>();
        }

        private void Update()
        {
            if (!Started) return;
            if (Input.GetKeyDown(KeyCode.Escape)) HudView.Instance?.TogglePause();
            if (Paused) return;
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
            // the engine pauses at half time: give the players a short break, then start the second half
            if (Engine.State.Phase == MatchPhase.HalfTime)
            {
                _celebrateTimer += Time.deltaTime;
                if (_celebrateTimer > 3f)
                {
                    _celebrateTimer = 0f;
                    Engine.ResumeFromHalfTime();
                }
            }
            // the full-time panel in the HUD owns what happens next: rematch or back to the menu

            SyncViews();
            UpdateAudio();
            UpdateCamera();

            if (Input.GetKeyDown(KeyCode.Space)) HudView.Instance?.PressShoot();
            if (Input.GetKeyDown(KeyCode.E)) HudView.Instance?.PressPass();
            if (Input.GetKeyDown(KeyCode.Q)) HudView.Instance?.PressTackle();
            if (Input.GetKeyDown(KeyCode.Tab)) { CycleControlMode(); HudView.Instance?.RefreshModeLabelPublic(); }
            if (Input.GetKeyDown(KeyCode.F1)) _camDebug = !_camDebug;
            if (Input.GetKeyDown(KeyCode.C))
            {
                CameraMode = (CameraMode + 1) % 6;
                PlayerPrefs.SetInt("handball.camera", CameraMode);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Starts a match at the chosen difficulty (the AI side is the away team).</summary>
        public void StartGame(Difficulty difficulty)
        {
            StartGame(difficulty, ControlMode.Team);
        }

        /// <summary>Starts a match at the chosen difficulty and puts the player in the chosen control mode.</summary>
        public void StartGame(Difficulty difficulty, ControlMode control)
        {
            foreach (var kv in _views) Destroy(kv.Value.gameObject);
            foreach (var r in _refereeViews) Destroy(r.gameObject);
            _views.Clear();
            _refereeViews.Clear();
            _exitTimers.Clear();

            Engine = new MatchEngine(20261223 + Random.Range(0, 1000), difficulty);
            _bootStage = "engine";
            Engine.StartMatch();
            CameraMode = PlayerPrefs.GetInt("handball.camera", 0);
            SetControlMode(control);
            _bootStage = "players";
            CreatePlayerViews();
            _bootStage = "referees";
            CreateRefereeViews();
            Started = true;
        }

        /// <summary>Applies the choices made on the menu: the human side's defensive system, attacking shape and camera.</summary>
        public void ApplyPreMatch(DefenceSystem defence, AttackSystem attack, int camera)
        {
            if (Engine != null)
            {
                var team = Engine.HumanTeam ?? Engine.Home;
                team.Defence = defence;
                team.Attack = attack;
            }
            CameraMode = camera;
            PlayerPrefs.SetInt("handball.camera", camera);
            PlayerPrefs.Save();
        }

        public void RestartMatch()
        {
            foreach (var kv in _views) Destroy(kv.Value.gameObject);
            foreach (var r in _refereeViews) Destroy(r.gameObject);
            _views.Clear();
            _refereeViews.Clear();
            Engine = new MatchEngine(20261223 + Random.Range(0, 1000));
            _bootStage = "engine";
            Engine.StartMatch();
            _bootStage = "players";
            CreatePlayerViews();
            _bootStage = "referees";
            CreateRefereeViews();
        }

        /// <summary>Gives the referee nearest the event the hand signal the rules call for.</summary>
        private void SignalNearest(MatchEvent ev, float radius)
        {
            var sig = RefereeSignals.For(ev.Type, ev.Text, out float hold);
            if (sig == HandSignal.None) return;

            RefereeView nearest = null;
            float bestD = radius;
            foreach (var r in _refereeViews)
            {
                if (r == null || r.Model == null) continue;
                float dd = (r.Model.Position - ev.Position).LengthXZ;
                if (dd < bestD) { bestD = dd; nearest = r; }
            }
            if (nearest != null) nearest.Signal(sig, hold);
        }

        /// <summary>Plays the whistle and the roar for the events that have just happened.</summary>
        private void UpdateAudio()
        {
            if (_audio == null || Engine == null) return;
            var events = Engine.State.Events;
            if (events.Count == _lastAudioEvent) return;

            for (int i = _lastAudioEvent; i < events.Count; i++)
            {
                var ev = events[i];
                switch (ev.Type)
                {
                    case MatchEventType.Goal:
                        _audio.Goal();
                        _audio.Net();
                        if (_crowd != null) _crowd.Celebrate();
                        SignalNearest(ev, 6f);
                        break;
                    case MatchEventType.Suspension:
                    case MatchEventType.Disqualification:
                    case MatchEventType.Timeout:
                        // the table horn, not the referee: this is the hall announcing a punishment
                        _audio.Buzzer();
                        SignalNearest(ev, 18f);
                        break;
                    case MatchEventType.Foul:
                    case MatchEventType.PassivePlayCall:
                    case MatchEventType.SevenMetre:
                        _audio.Whistle();
                        // the referee nearest the action raises his arm
                        RefereeView nearest = null;
                        float bestD = 99f;
                        foreach (var r in _refereeViews)
                        {
                            if (r == null || r.Model == null) continue;
                            float dd = (r.Model.Position - ev.Position).LengthXZ;
                            if (dd < bestD) { bestD = dd; nearest = r; }
                        }
                        SignalNearest(ev, 18f);
                        break;
                    case MatchEventType.Block:
                    case MatchEventType.Rebound:
                        _audio.Thump();
                        break;
                    case MatchEventType.Shot:
                        _audio.CrowdSwell();
                        break;
                    case MatchEventType.Warning:
                    case MatchEventType.PassivePlayWarning:
                    case MatchEventType.ThrowIn:
                    case MatchEventType.GoalKeeperThrow:
                    case MatchEventType.ThrowOff:
                        SignalNearest(ev, 22f);
                        break;
                    case MatchEventType.HalfTime:
                    case MatchEventType.FullTime:
                        _audio.Whistle();
                        break;
                }
            }
            _lastAudioEvent = events.Count;
        }

        private void SyncViews()
        {
            float halfW = HandballSpec.HalfWidth;
            foreach (var kv in _views)
            {
                var view = kv.Value;
                var p = kv.Key;
                bool onCourt = p.OnCourt && !p.IsDisqualified;

                if (onCourt)
                {
                    if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
                    _exitTimers[p] = 0f;
                    view.Sync(Time.deltaTime);
                    continue;
                }

                // leaving the court: a suspended or substituted player walks to his bench and sits down
                float exit = _exitTimers.TryGetValue(p, out var t) ? t : 0f;
                bool justLeft = exit <= 0f && (p.SuspensionTimer > 0f || p.IsDisqualified);
                if (justLeft || (exit > 0f && exit < 2.6f))
                {
                    if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
                    exit += Time.deltaTime;
                    _exitTimers[p] = exit;

                    float side = p.Side == Side.Home ? -1f : 1f;
                    Vector3 bench = new Vector3(side * 6f, 0f, -(halfW + 2.4f));
                    Vector3 here = view.transform.position;
                    Vector3 next = Vector3.MoveTowards(here, bench, Time.deltaTime * 4.2f);
                    view.transform.position = next;
                    if ((bench - next).sqrMagnitude > 0.04f)
                    {
                        Vector3 dir = bench - next;
                        view.transform.rotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z));
                    }
                    if (exit >= 2.6f) view.gameObject.SetActive(false);
                    continue;
                }

                if (view.gameObject.activeSelf) view.gameObject.SetActive(false);
            }

            foreach (var r in _refereeViews) r.Sync(Time.deltaTime);

            if (BallView != null)
            {
                Vec3 p = Engine.Ball.Position;
                BallView.position = new Vector3(p.X, p.Y, p.Z);
            }
        }

        /// <summary>False until the player presses Start on the menu.</summary>
        public bool Started;
        /// <summary>True while the pause overlay is up: the simulation does not advance.</summary>
        public bool Paused;

        public int CameraMode;   // 0 = broadcast director, 1 = main sideline, 2 = behind the goal, 3 = crane, 4 = follow the ball

        // everything in the hall sits on the default layer, so the mask is simply "all of it". It exists as a
        // named constant so the intent is explicit and it is one place to change if layers are ever added.
        private const int CameraBlockers = ~0;
        private float _camWanted, _camActual;
        // F1 diagnostics: the cast result, the overlap at the final position, the collider count and the two
        // nearest pieces of geometry by name. A grey slab with no collider is invisible to a cast, so the
        // nearest renderer is what names it.
        private string _camCast = "cast -", _camInside = "inside -", _camNear = "near -";
        private int _camResolved, _camColliders, _dbgTick;
        private GUIStyle _camStyle;
        private bool _camDebug;

        private void UpdateCamera()
        {
            if (Cam == null) return;
            Vec3 b = Engine.Ball.Position;
            Vector3 ball = new Vector3(b.X, b.Y, b.Z);
            float halfL = HandballSpec.HalfLength;
            float halfW = HandballSpec.HalfWidth;

            int mode = CameraMode;
            bool cut = false;
            if (mode == 0) mode = Director(ball, out cut);
            _camResolved = mode;

            Vector3 target, wanted;
            switch (mode)
            {
                case 1:   // main sideline: the broadcast high wide, a touch behind the touchline
                    target = new Vector3(ball.x * 0.55f, 0.4f, ball.z * 0.35f);
                    wanted = new Vector3(ball.x * 0.35f, 10.5f, -(halfW + 8.5f));
                    break;

                case 2:   // low behind the attacking goal, on the goal-line side
                    target = new Vector3(ball.x * 0.7f, 0.9f, ball.z * 0.5f);
                    wanted = new Vector3(-(ball.x >= 0f ? 1f : -1f) * (halfL + 4.5f), 2.6f, ball.z * 0.25f);
                    break;

                case 3:   // crane, high behind one goal looking down the court
                    target = new Vector3(ball.x * 0.5f, 0f, ball.z * 0.4f);
                    // the roof sits at 12.5 m and covers the whole hall, so a crane above it frames the roof
                    // top and nothing else: that was the flat grey void after kickoff, and cycling the
                    // camera cured it because every other angle sits under the roof
                    // in front of the end-wall extractor, not behind it: at x -26 the lens sat 1.8 m from a
                    // grey duct that then filled half the frame
                    wanted = new Vector3(-(halfL + 2.2f), 8.6f, ball.z * 0.2f - 2f);
                    break;

                case 5:   // over the shoulder of the player you control: close enough to read the animation
                {
                    var mine = Engine.HumanControlled;
                    PlayerView mineView = null;
                    if (mine != null) _views.TryGetValue(mine, out mineView);
                    Vector3 anchor = mineView != null ? mineView.transform.position : ball;
                    float facing = mineView != null ? mineView.transform.eulerAngles.y : 0f;
                    target = anchor + new Vector3(0f, 1.45f, 0f);
                    wanted = anchor + Quaternion.Euler(0f, facing, 0f) * new Vector3(0.9f, 0f, -3.4f)
                             + new Vector3(0f, 2.5f, 0f);
                    break;
                }

                case 4:   // steadicam following the ball, low and close
                    // waist height with a slight downward tilt: lifting it to 5 m put the roof and the top of
                    // the stands in frame
                    target = ball + new Vector3(0f, 0.4f, 0f);
                    wanted = ball + new Vector3(-7.5f, 3.2f, -8.5f);
                    break;

                default:  // corner camera
                    target = new Vector3(ball.x * 0.6f, 0.3f, ball.z * 0.4f);
                    wanted = new Vector3(-(halfL + 6.5f), 7.6f, -(halfW + 5.5f));
                    break;
            }

            // the camera stays inside the hall: the steadicam used to follow the ball out through the
            // boards and end up in the crowd, half the frame filled with seats
            // The hall's box, a metre inside the walls, and under the supply ducts at 10.9 m. This is the
            // guarantee: even if a cast misses, the camera cannot leave the building or climb into the roof
            // clutter, which is how it ended up outside at x -26 looking through a grey extractor.
            float maxX = halfL + 9.4f, maxZ = halfW + 9.4f;
            wanted.x = Mathf.Clamp(wanted.x, -maxX, maxX);
            // the hall's walls sit at halfW + 10.1, so the camera stops short of them: 10.5 put it inside the
            // wall, where the wall filled the frame and the cast could not report it
            wanted.z = Mathf.Clamp(wanted.z, -maxZ, maxZ);
            wanted.y = Mathf.Clamp(wanted.y, 2.4f, 8.8f);   // under the ducts at 10.9 m, not just under the roof

            // The camera must not end up inside the stands, a wall or the roof. A thin ray slipped past the
            // seat boxes and reported nothing, so this is a sphere cast from a pivot that is guaranteed to be
            // in open air, followed by a check of the final position: if it is still inside something the
            // camera walks in towards the pivot until it is clear.
            Vector3 pivot = target + new Vector3(0f, 0.9f, 0f);
            _camWanted = (wanted - pivot).magnitude;
            Vector3 dir = wanted - pivot;
            float dist = dir.magnitude;
            if (dist > 0.01f)
            {
                dir /= dist;
                RaycastHit hit;
                if (Physics.SphereCast(pivot, 0.7f, dir, out hit, dist, CameraBlockers, QueryTriggerInteraction.Ignore))
                    wanted = pivot + dir * Mathf.Max(1.8f, hit.distance - 0.2f);

                // Six probes down the segment. The single cast above can slip past a thin box, and a missed
                // hit leaves the lens inside it with nothing reported; the probes stop at the last clear
                // sample instead, which is the same answer the cast would have given had it seen the box.
                float clear = 1f;
                for (int i = 1; i <= 6; i++)
                {
                    float t = i / 6f;
                    if (Physics.CheckSphere(Vector3.Lerp(pivot, wanted, t), 0.45f, CameraBlockers, QueryTriggerInteraction.Ignore))
                    {
                        clear = (i - 1) / 6f;
                        break;
                    }
                }
                if (clear < 1f) wanted = Vector3.Lerp(pivot, wanted, clear);
                for (int i = 0; i < 8; i++)
                {
                    if (!Physics.CheckSphere(wanted, 0.55f, CameraBlockers, QueryTriggerInteraction.Ignore)) break;
                    wanted = Vector3.Lerp(wanted, pivot, 0.25f);
                }
            }
            _camActual = (wanted - pivot).magnitude;
            if (_camDebug) CamDiag(pivot, wanted);

            if (cut)
            {
                // a broadcast cut is instant; only continuous modes glide
                Cam.transform.position = wanted;
            }
            else
            {
                float speed = mode == 4 ? 6f : 2.4f;
                Cam.transform.position = Vector3.Lerp(Cam.transform.position, wanted, Time.deltaTime * speed);
            }
            Cam.transform.LookAt(target + new Vector3(0f, 0.6f, 0f));
        }

        /// <summary>
        /// Everything F1 needs to name the thing in front of the lens. Runs on the resolved position, not the
        /// gliding one, so it describes what the clamp decided.
        /// </summary>
        private void CamDiag(Vector3 pivot, Vector3 wanted)
        {
            if ((++_dbgTick % 20) != 0) return;
            Vector3 d = wanted - pivot;
            float dist = d.magnitude;
            _camCast = "cast none";
            if (dist > 0.01f)
            {
                RaycastHit h;
                if (Physics.SphereCast(pivot, 0.7f, d / dist, out h, dist, CameraBlockers, QueryTriggerInteraction.Ignore))
                    _camCast = "cast " + ColliderName(h.collider) + " at " + h.distance.ToString("0.0") + " m";
            }
            var inside = Physics.OverlapSphere(wanted, 0.55f, CameraBlockers, QueryTriggerInteraction.Ignore);
            _camInside = inside.Length == 0 ? "inside clear" : "inside " + ColliderName(inside[0]) + " x" + inside.Length;
            _camColliders = UnityEngine.Object.FindObjectsOfType<Collider>().Length;

            Vector3 pos = Cam.transform.position;
            var rends = UnityEngine.Object.FindObjectsOfType<MeshRenderer>();
            string first = "none", second = "none";
            float bd = float.MaxValue, sd = float.MaxValue;
            foreach (var r in rends)
            {
                if (r == null || !r.enabled) continue;
                float dd = Vector3.Distance(r.bounds.ClosestPoint(pos), pos);
                if (dd < bd) { sd = bd; second = first; bd = dd; first = r.gameObject.name; }
                else if (dd < sd) { sd = dd; second = r.gameObject.name; }
            }
            _camNear = "near " + first + " " + bd.ToString("0.0") + " m / " + second + " " + sd.ToString("0.0") + " m";
        }

        private static string ColliderName(Collider c)
        {
            return c == null ? "?" : c.gameObject.name;
        }

        private int _shotIndex;
        private float _shotTimer;

        /// <summary>
        /// The broadcast director: holds a shot for a few seconds, cuts on possession changes and on goals,
        /// and never sits on the same angle twice in a row.
        /// </summary>
        private int Director(Vector3 ball, out bool cut)
        {
            cut = false;
            _shotTimer -= Time.deltaTime;

            bool possessionChanged = Engine.State.Possession != _lastPossession;
            if (possessionChanged) _lastPossession = Engine.State.Possession;

            int events = Engine.State.Events.Count;
            bool goalScored = events != _lastEventCount;
            if (goalScored)
            {
                _lastEventCount = events;

                // a goal gets the goal-line camera straight away, the way a broadcast does
                var evs = Engine.State.Events;
                bool goal = evs.Count > 0 && evs[evs.Count - 1].Type == MatchEventType.Goal;
                if (goal && Engine.State.Phase == MatchPhase.GoalScored)
                {
                    _currentShot = 2;
                    _shotTimer = 2.4f;
                    cut = true;
                    return _currentShot;
                }
                if (_shotTimer > 1.2f) _shotTimer = 0.9f;   // react to the goal without cutting on every event
            }

            if (_shotTimer <= 0f)
            {
                // hold a shot for five to eight seconds, then move to a different angle
                _shotTimer = 5.5f + 2.5f * (Mathf.Abs(ball.x) / 20f);
                cut = true;
                int[] order = (possessionChanged || goalScored)
                    ? new[] { 1, 3, 4, 2, 0 }
                    : new[] { 1, 4, 3, 0 };
                _shotIndex = (_shotIndex + 1) % order.Length;
                _currentShot = order[_shotIndex];
            }
            return _currentShot;
        }

        private int _currentShot = 1;
        private Side _lastPossession;
        private int _lastEventCount;

        // ------------------------------------------------------------------ HUD hooks
        /// <summary>Cycles AI -> whole team -> one player -> goalkeeper.</summary>
        /// <summary>Hands control to the next court player (single-player mode), skipping the goalkeeper.</summary>
        public void SwitchControlledPlayer()
        {
            if (Engine == null || Engine.HumanTeam == null) return;
            var players = new List<Player>();
            foreach (var p in Engine.HumanTeam.OnCourtPlayers())
                if (p.IsActive && !p.IsGoalkeeper) players.Add(p);
            if (players.Count == 0) return;

            int current = Engine.FixedControlled != null ? players.IndexOf(Engine.FixedControlled) : -1;
            Engine.FixedControlled = players[(current + 1 + players.Count) % players.Count];
        }

        /// <summary>Cycles the attacking shape of the human team: 3-3 or 2-4.</summary>
        public void CycleAttack()
        {
            if (Engine == null) return;
            var team = Engine.HumanTeam ?? Engine.Home;
            team.Attack = team.Attack == AttackSystem.ThreeThree ? AttackSystem.TwoFour : AttackSystem.ThreeThree;
        }

        public string AttackLabel
        {
            get
            {
                if (Engine == null) return "3-3";
                var team = Engine.HumanTeam ?? Engine.Home;
                return team.Attack == AttackSystem.ThreeThree ? "3-3" : "2-4";
            }
        }

        /// <summary>Asks for a time-out for the human team, if the rules still allow one.</summary>
        public void CallTimeout()
        {
            if (Engine == null) return;
            var side = Engine.HumanTeam != null ? Engine.HumanTeam.Side : Side.Home;
            Engine.CallTeamTimeout(side);
        }

        /// <summary>Cycles the defensive system of the human team: 6-0, 5-1, 3-2-1.</summary>
        public void CycleDefence()
        {
            if (Engine == null) return;
            var team = Engine.HumanTeam ?? Engine.Home;
            team.Defence = team.Defence == DefenceSystem.SixZero ? DefenceSystem.FiveOne
                         : team.Defence == DefenceSystem.FiveOne ? DefenceSystem.ThreeTwoOne
                         : DefenceSystem.SixZero;
        }

        public string DefenceLabel
        {
            get
            {
                if (Engine == null) return "6-0";
                var team = Engine.HumanTeam ?? Engine.Home;
                return team.Defence == DefenceSystem.SixZero ? "6-0"
                     : team.Defence == DefenceSystem.FiveOne ? "5-1" : "3-2-1";
            }
        }

        public void CycleControlMode()
        {
            ControlMode next;
            switch (Engine.ControlMode)
            {
                case ControlMode.None: next = ControlMode.Team; break;
                case ControlMode.Team: next = ControlMode.Player; break;
                case ControlMode.Player: next = ControlMode.Goalkeeper; break;
                default: next = ControlMode.None; break;
            }
            SetControlMode(next);
        }

        public void SetControlMode(ControlMode mode)
        {
            PlayerPrefs.SetInt("handball.control", (int)mode);
            PlayerPrefs.Save();
            Engine.ControlMode = mode;
            if (mode == ControlMode.None)
            {
                Engine.HumanTeam = null;
                Engine.HumanControlled = null;
                Engine.FixedControlled = null;
                _humanMode = false;
                return;
            }

            _humanMode = true;
            Engine.HumanTeam = Engine.Home;
            Engine.FixedControlled = mode == ControlMode.Player
                ? (Engine.Home.ByRole(PlayerRole.CentreBack) ?? Engine.Home.ByRole(PlayerRole.LeftBack))
                : null;
            Engine.HumanControlled = ControlSelector.Select(Engine, Engine.Home.Side, mode, Engine.FixedControlled);
        }

        public void ToggleHumanMode(bool on) { SetControlMode(on ? ControlMode.Team : ControlMode.None); }

        /// <summary>Name of the active camera, for the on-screen label.</summary>
        public string CameraModeLabel
        {
            get
            {
                switch (CameraMode)
                {
                    case 1: return "MAIN";
                    case 2: return "BEHIND GOAL";
                    case 3: return "CRANE";
                    case 4: return "STEADICAM";
                    case 5: return "PLAYER";
                    default: return "BROADCAST";
                }
            }
        }

        public string ControlModeLabel
        {
            get
            {
                switch (Engine.ControlMode)
                {
                    case ControlMode.Team: return "TEAM";
                    case ControlMode.Player: return "ONE PLAYER";
                    case ControlMode.Goalkeeper: return "KEEPER";
                    default: return "AI";
                }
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
