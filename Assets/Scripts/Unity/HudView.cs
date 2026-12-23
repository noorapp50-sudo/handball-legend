using UnityEngine;
using UnityEngine.UI;
using Handball.Core;

namespace Handball.Unity
{
    /// <summary>Scoreboard, clock, half indicator and the on-screen touch controls.</summary>
    public sealed class HudView : MonoBehaviour
    {
        public static HudView Instance { get; private set; }

        private Text _scoreText, _clockText, _phaseText, _homeText, _awayText, _ticker;
        private int _lastEventCount;
        private HandballGame _game;
        private float _shootHold;
        private TouchStick _stick;
        private Text _modeLabel;
        private Button _modeButton;
        private Text _cameraLabel;
        private Text _defenceLabel;
        private Text _attackLabel;
        private Text _statusText;
        private GameObject _lowerThird;
        private Text _ltHome, _ltAway, _ltScore, _ltClock;
        private Text _menuSummary;
        private Text _playerTag;
        private Image _staminaFill;
        private GameObject _staminaBar;
        private RectTransform _staminaFillRect;
        private GameObject _menuRoot;
        private GameObject _hudRoot;
        private GameObject _resultRoot;
        private GameObject _pauseRoot;
        private Text _resultScore;
        private Text _resultLine;
        private Text _resultStats;
        private Difficulty _selected = Difficulty.Normal;
        private ControlMode _selectedControl = ControlMode.Team;
        private Text _controlLabel;
        private Text _defenceNow, _attackNow, _cameraNow;
        private DefenceSystem _selectedDefence = DefenceSystem.SixZero;
        private AttackSystem _selectedAttack = AttackSystem.ThreeThree;
        private int _selectedCamera;

        private const string PrefDifficulty = "handball.difficulty";
        private const string PrefCamera = "handball.camera";
        private const string PrefControl = "handball.control";

        public static HudView Create(HandballGame game)
        {
            var go = new GameObject("HUD");
            var hud = go.AddComponent<HudView>();
            hud._game = game;
            Instance = hud;
            hud.Build();
            return hud;
        }

        private static Font GetFont()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (f == null) { try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
            return f;
        }

        private void Build()
        {
            var canvasGo = new GameObject("Canvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            if (Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            Font font = GetFont();

            // everything that belongs to a running match lives here, so the menu can hide all of it
            var hudGo = new GameObject("Hud");
            hudGo.transform.SetParent(canvasGo.transform, false);
            var hudRt = hudGo.AddComponent<RectTransform>();
            hudRt.anchorMin = Vector2.zero;
            hudRt.anchorMax = Vector2.one;
            hudRt.offsetMin = Vector2.zero;
            hudRt.offsetMax = Vector2.zero;
            _hudRoot = hudGo;

            _homeText = MakeText(hudRt.transform, "Home", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-330f, -70f), new Vector2(320f, 90f), 52, TextAnchor.MiddleRight, font, "NILE");
            _awayText = MakeText(hudRt.transform, "Away", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(330f, -70f), new Vector2(320f, 90f), 52, TextAnchor.MiddleLeft, font, "DELTA");
            _statusText = MakeText(hudRt.transform, "Status", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -112f), new Vector2(1200f, 44f), 26, TextAnchor.MiddleCenter, font, "");
            _statusText.color = new Color(1f, 0.84f, 0.45f);
            _ticker = MakeText(hudRt.transform, "Ticker", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -150f), new Vector2(1400f, 60f), 30, TextAnchor.MiddleCenter, font, "");
            _scoreText = MakeText(hudRt.transform, "Score", new Vector2(0f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -70f), new Vector2(900f, 120f), 84, TextAnchor.MiddleCenter, font, "0 - 0");
            _clockText = MakeText(hudRt.transform, "Clock", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-160f, -70f), new Vector2(300f, 110f), 64, TextAnchor.MiddleRight, font, "30:00");
            // stacked above the broadcast strip, which occupies 40 to 136 px: phase on top, then the
            // player you control, then the stamina bar
            _phaseText = MakeText(hudRt.transform, "Phase", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 270f), new Vector2(1200f, 70f), 40, TextAnchor.MiddleCenter, font, "");

            // touch controls
            MakeButton(hudRt.transform, "Pass", new Vector2(1f, 0f), new Vector2(-160f, 220f), new Vector2(220f, 120f), font,
                new Color(0.15f, 0.45f, 0.85f), () => PressPass());
            MakeButton(hudRt.transform, "Shoot", new Vector2(1f, 0f), new Vector2(-160f, 370f), new Vector2(220f, 150f), font,
                new Color(0.85f, 0.35f, 0.15f), () => BeginShoot());
            // in the same column as Pass and Shoot, under them: a brown panel floating over the middle of the
            // court was neither a button nor in a place a thumb can reach
            MakeButton(hudRt.transform, "Tackle", new Vector2(1f, 0f), new Vector2(-160f, 80f), new Vector2(220f, 120f), font,
                new Color(0.55f, 0.34f, 0.18f), () => PressTackle());
            _stick = TouchStick.Create(hudRt.transform, new Vector2(0f, 0f), new Vector2(210f, 210f), 300f, font);
            MakeButton(hudRt.transform, "CAM", new Vector2(0f, 1f), new Vector2(160f, -170f), new Vector2(260f, 90f), font,
                new Color(0.25f, 0.35f, 0.55f), () => { _game.CameraMode = (_game.CameraMode + 1) % 6; RefreshCameraLabel(); });
            _cameraLabel = MakeText(hudRt.transform, "CameraLabel", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(160f, -262f), new Vector2(260f, 46f), 26, TextAnchor.MiddleCenter, font, "BROADCAST");
            _cameraLabel.color = new Color(0.80f, 0.86f, 0.95f);
            MakeButton(hudRt.transform, "T/O", new Vector2(1f, 1f), new Vector2(-190f, -170f), new Vector2(110f, 70f), font,
                new Color(0.45f, 0.30f, 0.20f), () => _game.CallTimeout());
            MakeButton(hudRt.transform, "DEF", new Vector2(1f, 1f), new Vector2(-70f, -260f), new Vector2(110f, 70f), font,
                new Color(0.30f, 0.32f, 0.42f), () => { _game.CycleDefence(); RefreshDefenceLabel(); });
            _defenceLabel = MakeText(hudRt.transform, "DefenceLabel", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-70f, -315f), new Vector2(160f, 40f), 24, TextAnchor.MiddleCenter, font, "6-0");
            _defenceLabel.color = new Color(0.82f, 0.88f, 0.98f);
            MakeButton(hudRt.transform, "ATT", new Vector2(1f, 1f), new Vector2(-190f, -260f), new Vector2(110f, 70f), font,
                new Color(0.26f, 0.42f, 0.34f), () => { _game.CycleAttack(); RefreshAttackLabel(); });
            _attackLabel = MakeText(hudRt.transform, "AttackLabel", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-190f, -315f), new Vector2(160f, 40f), 24, TextAnchor.MiddleCenter, font, "3-3");
            _attackLabel.color = new Color(0.82f, 0.98f, 0.88f);
            MakeButton(hudRt.transform, "II", new Vector2(1f, 1f), new Vector2(-70f, -170f), new Vector2(90f, 70f), font,
                new Color(0.22f, 0.24f, 0.30f), () => TogglePause());
            _modeButton = MakeButton(hudRt.transform, "AI", new Vector2(0f, 1f), new Vector2(160f, -70f), new Vector2(260f, 90f), font,
                new Color(0.20f, 0.60f, 0.35f), () =>
                {
                    // in single-player mode the button switches player; otherwise it changes the mode
                    if (_game.Engine != null && _game.Engine.ControlMode == ControlMode.Player) _game.SwitchControlledPlayer();
                    else _game.CycleControlMode();
                    RefreshModeLabel();
                });

            BuildMenu(canvasGo.transform, font);
            // the menu is what the game opens on, so the in-match HUD must start hidden
            if (_menuRoot != null) _menuRoot.SetActive(true);
            if (_hudRoot != null) _hudRoot.SetActive(false);
            BuildResult(canvasGo.transform, font);
            BuildPause(canvasGo.transform, font);
            // inside the HUD root, so the menu hides it with the rest: parented to the canvas it kept
            // drawing the 0 - 0 and 30:00 strip over the menu at boot
            BuildLowerThird(hudRt.transform, font);
            BuildPlayerTag(canvasGo.transform, font);
        }

        /// <summary>Who you are controlling and how much he has left in the tank.</summary>
        private void BuildPlayerTag(Transform parent, Font font)
        {
            _playerTag = MakeText(parent, "PlayerTag", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 197f), new Vector2(900f, 44f), 26, TextAnchor.MiddleCenter, font, "");
            _playerTag.color = new Color(0.85f, 0.92f, 1f);

            var barGo = new GameObject("StaminaBar");
            barGo.transform.SetParent(parent, false);
            var rt = barGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 157f);
            rt.sizeDelta = new Vector2(420f, 14f);
            var bg = barGo.AddComponent<Image>();
            bg.color = new Color(0.10f, 0.12f, 0.16f, 0.85f);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(barGo.transform, false);
            var frt = fillGo.AddComponent<RectTransform>();
            frt.anchorMin = new Vector2(0f, 0f);
            frt.anchorMax = new Vector2(1f, 1f);
            frt.offsetMin = new Vector2(2f, 2f);
            frt.offsetMax = new Vector2(-2f, -2f);
            _staminaFillRect = frt;
            _staminaFill = fillGo.AddComponent<Image>();
            _staminaFill.color = new Color(0.35f, 0.80f, 0.45f, 0.95f);
            barGo.SetActive(false);
            _staminaBar = barGo;
        }

        /// <summary>The broadcast lower third: the strip a television director keeps on screen.</summary>
        private void BuildLowerThird(Transform parent, Font font)
        {
            var root = new GameObject("LowerThird");
            root.transform.SetParent(parent, false);
            var rt = root.AddComponent<RectTransform>();
            // bottom centre: at the bottom left it sat under the movement stick, a 300 px circle centred at
            // 210,210, so half of the strip was hidden behind it
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 40f);
            rt.sizeDelta = new Vector2(620f, 96f);
            _lowerThird = root;

            var bar = root.AddComponent<Image>();
            bar.color = new Color(0.04f, 0.06f, 0.10f, 0.82f);

            var accentGo = new GameObject("Accent");
            accentGo.transform.SetParent(root.transform, false);
            var art = accentGo.AddComponent<RectTransform>();
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.anchoredPosition = Vector2.zero;
            art.sizeDelta = new Vector2(10f, 0f);
            var accent = accentGo.AddComponent<Image>();
            accent.color = new Color(0.95f, 0.62f, 0.12f, 0.95f);

            // MakeText pivots at the centre, so an offset of 28 put the left half of the box off screen and
            // the abbreviations read as "...LE" and "ELTA"
            _ltHome = MakeText(root.transform, "LtHome", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(130f, 18f), new Vector2(200f, 40f), 28, TextAnchor.MiddleLeft, font, "NILE");
            _ltAway = MakeText(root.transform, "LtAway", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(130f, -22f), new Vector2(200f, 40f), 28, TextAnchor.MiddleLeft, font, "DELTA");
            _ltScore = MakeText(root.transform, "LtScore", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(300f, 0f), new Vector2(220f, 80f), 54, TextAnchor.MiddleCenter, font, "0 - 0");
            _ltClock = MakeText(root.transform, "LtClock", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(470f, 0f), new Vector2(140f, 60f), 30, TextAnchor.MiddleRight, font, "30:00");
            _ltClock.color = new Color(1f, 0.86f, 0.45f);
        }

        /// <summary>The pause overlay: resume, restart or go back to the menu.</summary>
        private void BuildPause(Transform parent, Font font)
        {
            var panelGo = new GameObject("Pause");
            panelGo.transform.SetParent(parent, false);
            var rt = panelGo.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var bg = panelGo.AddComponent<Image>();
            bg.color = new Color(0.02f, 0.04f, 0.07f, 0.82f);
            _pauseRoot = panelGo;

            MakeText(panelGo.transform, "Paused", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 160f), new Vector2(800f, 100f), 72, TextAnchor.MiddleCenter, font, "PAUSED");

            MakeButton(panelGo.transform, "RESUME", new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(420f, 96f), font,
                new Color(0.20f, 0.55f, 0.35f), () => TogglePause());
            MakeButton(panelGo.transform, "RESTART", new Vector2(0.5f, 0.5f), new Vector2(0f, -90f), new Vector2(420f, 96f), font,
                new Color(0.75f, 0.45f, 0.12f), () => { _game.RestartMatch(); TogglePause(); });
            MakeButton(panelGo.transform, "MAIN MENU", new Vector2(0.5f, 0.5f), new Vector2(0f, -210f), new Vector2(420f, 96f), font,
                new Color(0.26f, 0.30f, 0.40f), () => ShowMenu());

            panelGo.SetActive(false);
        }

        /// <summary>Opens or closes the pause overlay and freezes the simulation with it.</summary>
        public void TogglePause()
        {
            if (_game == null || !_game.Started || _pauseRoot == null) return;
            bool open = !_pauseRoot.activeSelf;
            _pauseRoot.SetActive(open);
            _game.Paused = open;
        }

        /// <summary>The full-time panel: final score, the winner and the two ways out.</summary>
        private void BuildResult(Transform parent, Font font)
        {
            var panelGo = new GameObject("Result");
            panelGo.transform.SetParent(parent, false);
            var rt = panelGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(1200f, 620f);
            var bg = panelGo.AddComponent<Image>();
            bg.color = new Color(0.04f, 0.06f, 0.10f, 0.95f);
            _resultRoot = panelGo;

            MakeText(panelGo.transform, "FullTime", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 210f), new Vector2(900f, 70f), 44, TextAnchor.MiddleCenter, font, "FULL TIME");
            _resultScore = MakeText(panelGo.transform, "ResultScore", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 90f), new Vector2(1000f, 150f), 110, TextAnchor.MiddleCenter, font, "0 - 0");
            _resultLine = MakeText(panelGo.transform, "ResultLine", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -20f), new Vector2(1000f, 60f), 36, TextAnchor.MiddleCenter, font, "");

            _resultStats = MakeText(panelGo.transform, "ResultStats", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -95f), new Vector2(1000f, 90f), 26, TextAnchor.MiddleCenter, font, "");

            MakeButton(panelGo.transform, "REMATCH", new Vector2(0.5f, 0.5f), new Vector2(-170f, -160f), new Vector2(300f, 100f), font,
                new Color(0.85f, 0.55f, 0.10f), () => { _game.RestartMatch(); HideResult(); });
            MakeButton(panelGo.transform, "MENU", new Vector2(0.5f, 0.5f), new Vector2(170f, -160f), new Vector2(300f, 100f), font,
                new Color(0.25f, 0.30f, 0.40f), () => ShowMenu());

            panelGo.SetActive(false);
        }

        private void HideResult()
        {
            if (_resultRoot != null) _resultRoot.SetActive(false);
        }

        private void ShowMenu()
        {
            HideResult();
            if (_pauseRoot != null) _pauseRoot.SetActive(false);
            if (_game != null) { _game.Paused = false; _game.Started = false; }   // freeze the match while the menu is up
            if (_menuRoot != null) _menuRoot.SetActive(true);
            if (_hudRoot != null) _hudRoot.SetActive(false);
        }

        private void RefreshResult()
        {
            if (_resultRoot == null || _game == null || _game.Engine == null) return;
            MatchState s = _game.Engine.State;
            bool finished = s.Phase == MatchPhase.Finished;
            if (_resultRoot.activeSelf != finished) _resultRoot.SetActive(finished);
            if (!finished) return;

            int h = _game.Engine.Home.Score, a = _game.Engine.Away.Score;
            _resultScore.text = h + " - " + a;
            string line = h == a ? "Draw" : (h > a ? _game.Engine.Home.Name + " win" : _game.Engine.Away.Name + " win");
            if (!string.IsNullOrEmpty(s.ShootoutSummary)) line += "   ·   decided on 7 m throws " + s.ShootoutSummary;
            _resultLine.text = line;

            // the numbers a coach looks at first
            var home = _game.Engine.Home;
            var away = _game.Engine.Away;
            int homeConv = home.Shots > 0 ? (int)(100f * home.Goals / home.Shots + 0.5f) : 0;
            int awayConv = away.Shots > 0 ? (int)(100f * away.Goals / away.Shots + 0.5f) : 0;
            float total = home.TotalPossession + away.TotalPossession;
            int homePoss = total > 0.01f ? (int)(100f * home.TotalPossession / total + 0.5f) : 50;

            Player homeTop = null, awayTop = null;
            foreach (var p in home.Players) if (homeTop == null || p.Goals > homeTop.Goals) homeTop = p;
            foreach (var p in away.Players) if (awayTop == null || p.Goals > awayTop.Goals) awayTop = p;

            _resultStats.text =
                home.Name + ":  shots " + home.Shots + " (" + homeConv + "%)  ·  saves " + home.Saves +
                "  ·  suspensions " + home.Suspensions + "  ·  fast breaks " + home.FastBreakGoals +
                "  ·  top scorer " + (homeTop != null && homeTop.Goals > 0 ? homeTop.Name + " " + homeTop.Goals : "-") + "\n" +
                away.Name + ":  shots " + away.Shots + " (" + awayConv + "%)  ·  saves " + away.Saves +
                "  ·  suspensions " + away.Suspensions + "  ·  fast breaks " + away.FastBreakGoals +
                "  ·  top scorer " + (awayTop != null && awayTop.Goals > 0 ? awayTop.Name + " " + awayTop.Goals : "-") + "\n" +
                "possession " + homePoss + "% - " + (100 - homePoss) + "%";
        }

        /// <summary>The opening menu: title, difficulty and start. Nothing simulates until Start.</summary>
        private void BuildMenu(Transform parent, Font font)
        {
            // the last chosen difficulty comes back next launch
            _selected = (Difficulty)PlayerPrefs.GetInt(PrefDifficulty, (int)Difficulty.Normal);
            _selectedCamera = PlayerPrefs.GetInt("handball.camera", 0);
            var panelGo = new GameObject("Menu");
            panelGo.transform.SetParent(parent, false);
            var rt = panelGo.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var bg = panelGo.AddComponent<Image>();
            bg.color = new Color(0.03f, 0.05f, 0.09f, 0.97f);
            _menuRoot = panelGo;

            // the arena photograph behind the menu, if the art shipped with the build
            Texture2D tex = null;
            try { tex = Resources.Load<Texture2D>("Art/menu-bg"); } catch { }
            if (tex != null)
            {
                var photoGo = new GameObject("MenuPhoto");
                photoGo.transform.SetParent(panelGo.transform, false);
                var prt = photoGo.AddComponent<RectTransform>();
                prt.anchorMin = Vector2.zero;
                prt.anchorMax = Vector2.one;
                prt.offsetMin = Vector2.zero;
                prt.offsetMax = Vector2.zero;
                var photo = photoGo.AddComponent<RawImage>();
                photo.texture = tex;
                photo.color = new Color(0.85f, 0.88f, 0.95f, 1f);

                // a dark scrim so the title and the buttons stay readable over the photograph
                var scrimGo = new GameObject("MenuScrim");
                scrimGo.transform.SetParent(panelGo.transform, false);
                var srt = scrimGo.AddComponent<RectTransform>();
                srt.anchorMin = Vector2.zero;
                srt.anchorMax = Vector2.one;
                srt.offsetMin = Vector2.zero;
                srt.offsetMax = Vector2.zero;
                var scrim = scrimGo.AddComponent<Image>();
                scrim.color = new Color(0.02f, 0.04f, 0.07f, 0.55f);
            }

            MakeText(panelGo.transform, "Title", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 430f), new Vector2(1400f, 120f), 92, TextAnchor.MiddleCenter, font, "HANDBALL LEGEND");
            MakeText(panelGo.transform, "Sub", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 345f), new Vector2(1200f, 50f), 32, TextAnchor.MiddleCenter, font,
                "IHF rules - 3 control modes - 5 cameras");

            MakeText(panelGo.transform, "DiffLabel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 280f), new Vector2(900f, 40f), 28, TextAnchor.MiddleCenter, font, "DIFFICULTY");
            MakeButton(panelGo.transform, "EASY", new Vector2(0.5f, 0.5f), new Vector2(-320f, 210f), new Vector2(260f, 80f), font,
                new Color(0.18f, 0.45f, 0.30f), () => SelectDifficulty(Difficulty.Easy));
            MakeButton(panelGo.transform, "NORMAL", new Vector2(0.5f, 0.5f), new Vector2(0f, 210f), new Vector2(260f, 80f), font,
                new Color(0.20f, 0.40f, 0.65f), () => SelectDifficulty(Difficulty.Normal));
            MakeButton(panelGo.transform, "HARD", new Vector2(0.5f, 0.5f), new Vector2(320f, 210f), new Vector2(260f, 80f), font,
                new Color(0.60f, 0.25f, 0.20f), () => SelectDifficulty(Difficulty.Hard));

            MakeText(panelGo.transform, "CtrlLabel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 145f), new Vector2(900f, 36f), 24, TextAnchor.MiddleCenter, font, "CONTROL");
            MakeButton(panelGo.transform, "WHOLE TEAM", new Vector2(0.5f, 0.5f), new Vector2(-330f, 80f), new Vector2(300f, 74f), font,
                new Color(0.18f, 0.42f, 0.62f), () => SelectControl(ControlMode.Team));
            MakeButton(panelGo.transform, "ONE PLAYER", new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(300f, 74f), font,
                new Color(0.24f, 0.50f, 0.36f), () => SelectControl(ControlMode.Player));
            MakeButton(panelGo.transform, "GOALKEEPER", new Vector2(0.5f, 0.5f), new Vector2(330f, 80f), new Vector2(300f, 74f), font,
                new Color(0.55f, 0.40f, 0.16f), () => SelectControl(ControlMode.Goalkeeper));


            MakeText(panelGo.transform, "DefLabel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -25f), new Vector2(900f, 36f), 24, TextAnchor.MiddleCenter, font, "DEFENCE");

            MakeButton(panelGo.transform, "6-0", new Vector2(0.5f, 0.5f), new Vector2(-330f, -88f), new Vector2(280f, 60f), font,
                new Color(0.20f, 0.40f, 0.62f), () => SelectDefence(DefenceSystem.SixZero));
            MakeButton(panelGo.transform, "5-1", new Vector2(0.5f, 0.5f), new Vector2(0f, -88f), new Vector2(280f, 60f), font,
                new Color(0.24f, 0.46f, 0.50f), () => SelectDefence(DefenceSystem.FiveOne));
            MakeButton(panelGo.transform, "3-2-1", new Vector2(0.5f, 0.5f), new Vector2(330f, -88f), new Vector2(280f, 60f), font,
                new Color(0.30f, 0.40f, 0.58f), () => SelectDefence(DefenceSystem.ThreeTwoOne));

            MakeText(panelGo.transform, "AttLabel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-470f, -155f), new Vector2(180f, 36f), 24, TextAnchor.MiddleCenter, font, "ATTACK");
            MakeButton(panelGo.transform, "3-3", new Vector2(0.5f, 0.5f), new Vector2(-170f, -155f), new Vector2(200f, 60f), font,
                new Color(0.26f, 0.42f, 0.34f), () => SelectAttack(AttackSystem.ThreeThree));
            MakeButton(panelGo.transform, "2-4", new Vector2(0.5f, 0.5f), new Vector2(70f, -155f), new Vector2(200f, 60f), font,
                new Color(0.34f, 0.42f, 0.30f), () => SelectAttack(AttackSystem.TwoFour));


            MakeText(panelGo.transform, "CamLabel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-560f, -220f), new Vector2(200f, 36f), 24, TextAnchor.MiddleCenter, font, "CAMERA");
            MakeButton(panelGo.transform, "TV", new Vector2(0.5f, 0.5f), new Vector2(-360f, -220f), new Vector2(170f, 58f), font,
                new Color(0.26f, 0.30f, 0.44f), () => SelectCamera(0));
            MakeButton(panelGo.transform, "SIDE", new Vector2(0.5f, 0.5f), new Vector2(-180f, -220f), new Vector2(170f, 58f), font,
                new Color(0.26f, 0.30f, 0.44f), () => SelectCamera(1));
            MakeButton(panelGo.transform, "GOAL", new Vector2(0.5f, 0.5f), new Vector2(0f, -220f), new Vector2(170f, 58f), font,
                new Color(0.26f, 0.30f, 0.44f), () => SelectCamera(2));
            MakeButton(panelGo.transform, "SKY", new Vector2(0.5f, 0.5f), new Vector2(180f, -220f), new Vector2(170f, 58f), font,
                new Color(0.26f, 0.30f, 0.44f), () => SelectCamera(3));
            MakeButton(panelGo.transform, "PLAYER", new Vector2(0.5f, 0.5f), new Vector2(360f, -220f), new Vector2(170f, 58f), font,
                new Color(0.26f, 0.30f, 0.44f), () => SelectCamera(5));


            MakeButton(panelGo.transform, "START MATCH", new Vector2(0.5f, 0.5f), new Vector2(0f, -320f), new Vector2(520f, 92f), font,
                new Color(0.85f, 0.55f, 0.10f), () => StartFromMenu());

            // one fixed readout for every choice, instead of a label per row that moved around and landed
            // on the buttons
            _menuSummary = MakeText(panelGo.transform, "MenuNow", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -390f), new Vector2(1500f, 36f), 26, TextAnchor.MiddleCenter, font, "");
            _menuSummary.color = new Color(0.80f, 0.88f, 0.98f);
            RefreshMenuSummary();

            // the two help lines sit under the button, never on it
            MakeText(panelGo.transform, "HowTo", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 110f), new Vector2(1500f, 36f), 22, TextAnchor.MiddleCenter, font,
                "stick = move - PASS - SHOOT (hold to load) - TACKLE - AI switches who you control - CAM switches camera");
            MakeText(panelGo.transform, "HowTo2", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 68f), new Vector2(1500f, 34f), 20, TextAnchor.MiddleCenter, font,
                "keyboard: WASD move, E pass, Space shoot, Q tackle, C camera, Tab control mode");
        }

        /// <summary>The single line that reports every menu choice, in one fixed place.</summary>
        private void RefreshMenuSummary()
        {
            if (_menuSummary == null) return;
            string diff = _selected == Difficulty.Easy ? "EASY" : _selected == Difficulty.Hard ? "HARD" : "NORMAL";
            string ctrl = _selectedControl == ControlMode.Player ? "ONE PLAYER"
                : _selectedControl == ControlMode.Goalkeeper ? "GOALKEEPER" : "WHOLE TEAM";
            string def = _selectedDefence == DefenceSystem.SixZero ? "6-0"
                : _selectedDefence == DefenceSystem.FiveOne ? "5-1" : "3-2-1";
            string att = _selectedAttack == AttackSystem.ThreeThree ? "3-3" : "2-4";
            string cam = _selectedCamera == 1 ? "SIDE" : _selectedCamera == 2 ? "GOAL"
                : _selectedCamera == 3 ? "SKY" : _selectedCamera == 4 ? "STEADICAM"
                : _selectedCamera == 5 ? "PLAYER" : "TV";
            _menuSummary.text = diff + "  ·  " + ctrl + "  ·  defence " + def + "  ·  attack " + att + "  ·  camera " + cam;
        }

        private void SelectDefence(DefenceSystem d)
        {
            _selectedDefence = d;
            RefreshMenuSummary();
        }

        private void SelectAttack(AttackSystem a)
        {
            _selectedAttack = a;
            RefreshMenuSummary();
        }

        private void SelectCamera(int index)
        {
            _selectedCamera = index;
            RefreshMenuSummary();
        }

        private void SelectControl(ControlMode mode)
        {
            _selectedControl = mode;
            RefreshMenuSummary();
        }

        private void SelectDifficulty(Difficulty d)
        {
            _selected = d;
            PlayerPrefs.SetInt(PrefDifficulty, (int)d);
            PlayerPrefs.Save();
            RefreshMenuSummary();
        }

        private void StartFromMenu()
        {
            if (_game == null) return;
            PlayerPrefs.SetInt(PrefDifficulty, (int)_selected);
            PlayerPrefs.Save();
            _game.StartGame(_selected, _selectedControl);
            _game.ApplyPreMatch(_selectedDefence, _selectedAttack, _selectedCamera);
            if (_menuRoot != null) _menuRoot.SetActive(false);
            if (_hudRoot != null) _hudRoot.SetActive(true);
        }

        private static Text MakeText(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offset, Vector2 size, int fontSize, TextAnchor align, Font font, string text)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = fontSize;
            t.alignment = align;
            t.color = Color.white;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        private Button MakeButton(Transform parent, string label, Vector2 anchor, Vector2 offset, Vector2 size,
            Font font, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Btn" + label);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.color = new Color(color.r, color.g, color.b, 0.85f);
            var btn = go.AddComponent<Button>();
            btn.onClick.AddListener(onClick);

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            var t = textGo.AddComponent<Text>();
            t.font = font;
            t.fontSize = 34;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.text = label;
            if (label == "AI") { _modeLabel = t; }
            return btn;
        }

        /// <summary>Lets the game refresh the on-screen control label after a keyboard change.</summary>
        public void RefreshModeLabelPublic()
        {
            RefreshModeLabel();
        }

        private void RefreshAttackLabel()
        {
            if (_attackLabel != null && _game != null) _attackLabel.text = _game.AttackLabel;
        }

        private void RefreshDefenceLabel()
        {
            if (_defenceLabel != null && _game != null) _defenceLabel.text = _game.DefenceLabel;
        }

        private void RefreshCameraLabel()
        {
            if (_cameraLabel != null && _game != null) _cameraLabel.text = _game.CameraModeLabel;
        }

        private void RefreshModeLabel()
        {
            if (_modeLabel != null && _game != null) _modeLabel.text = _game.ControlModeLabel;
        }

        public void PressShoot()
        {
            _shootHold = 0.45f;
        }

        private void BeginShoot() { PressShoot(); }
        public void PressPass() { _game.PressPass(); }
        public void PressTackle() { _game.PressTackle(); }

        private void Update()
        {
            if (_game == null || _game.Engine == null) return;
            RefreshResult();
            MatchState s = _game.Engine.State;
            Team home = _game.Engine.Home, away = _game.Engine.Away;

            if (_scoreText != null) _scoreText.text = home.Score + " - " + away.Score;

            if (_clockText != null)
            {
                float remaining = Mathf.Max(0f, s.ClockSeconds);
                int minutes = Mathf.FloorToInt(remaining / 60f);
                int seconds = Mathf.FloorToInt(remaining % 60f);
                _clockText.text = minutes.ToString("00") + ":" + seconds.ToString("00");
            }

            // short-handed spells and the passive-play forewarning, the two things a player must see
            if (_statusText != null)
            {
                string status = "";
                int homeDown = 0, awayDown = 0;
                foreach (var p in home.Players) if (p.SuspensionTimer > 0f) homeDown++;
                foreach (var p in away.Players) if (p.SuspensionTimer > 0f) awayDown++;
                if (homeDown > 0) status += home.Name + " " + homeDown + " down";
                if (awayDown > 0) status += (status.Length > 0 ? "   ·   " : "") + away.Name + " " + awayDown + " down";
                if (s.Possession == Side.Home && home.PassiveWarningActive) status += (status.Length > 0 ? "   ·   " : "") + "passive warning: " + home.Name;
                if (s.Possession == Side.Away && away.PassiveWarningActive) status += (status.Length > 0 ? "   ·   " : "") + "passive warning: " + away.Name;
                // the referee is letting a fouled attack run: the punishment is waiting for the next stoppage
                if (_game.Engine.AdvantageActive) status += (status.Length > 0 ? "   ·   " : "") + "ADVANTAGE";
                if (home.TimeoutsLeft > 0 || away.TimeoutsLeft > 0)
                    status += (status.Length > 0 ? "   ·   " : "") + "T/O " + home.TimeoutsLeft + "-" + away.TimeoutsLeft;
                _statusText.text = status;
            }

            // who is under the player's control, and his remaining stamina
            if (_playerTag != null)
            {
                var human = _game.Engine.HumanControlled;
                bool show = human != null && _game.Engine.ControlMode != ControlMode.None;
                if (show)
                {
                    int conv = human.Shots > 0 ? (int)(100f * human.Goals / human.Shots + 0.5f) : 0;
                    _playerTag.text = "YOU: " + human.Name + "  #" + human.Number +
                                      (human.Shots > 0 ? "   ·   shots " + human.Shots + "  goals " + human.Goals + "  (" + conv + "%)" : "");
                }
                else _playerTag.text = "";
                if (_staminaBar != null && _staminaBar.activeSelf != show) _staminaBar.SetActive(show);
                if (show && _staminaFill != null)
                {
                    float st = Mathf.Clamp01(human.Stamina);
                    if (_staminaFillRect != null) _staminaFillRect.anchorMax = new Vector2(st, 1f);
                    _staminaFill.color = st > 0.55f ? new Color(0.35f, 0.80f, 0.45f, 0.95f)
                                      : st > 0.30f ? new Color(0.95f, 0.78f, 0.25f, 0.95f)
                                                   : new Color(0.90f, 0.28f, 0.22f, 0.95f);
                }
            }

            // the lower third only belongs on the broadcast camera
            if (_lowerThird != null)
            {
                bool show = _game.CameraMode == 0;
                if (_lowerThird.activeSelf != show) _lowerThird.SetActive(show);
                if (show)
                {
                    _ltHome.text = home.Name;
                    _ltAway.text = away.Name;
                    _ltScore.text = home.Score + " - " + away.Score;
                    float rem = Mathf.Max(0f, s.ClockSeconds);
                    _ltClock.text = Mathf.FloorToInt(rem / 60f).ToString("00") + ":" + Mathf.FloorToInt(rem % 60f).ToString("00");
                }
            }

            if (_homeText != null) _homeText.text = home.Name;
            if (_awayText != null) _awayText.text = away.Name;

            // the last few referee decisions, newest first
            if (_ticker != null)
            {
                var events = _game.Engine.State.Events;
                if (events.Count != _lastEventCount)
                {
                    _lastEventCount = events.Count;
                    string line = "";
                    int shown = 0;
                    for (int i = events.Count - 1; i >= 0 && shown < 2; i--)
                    {
                        var ev = events[i];
                        if (ev.Type == MatchEventType.Info || ev.Type == MatchEventType.Substitution) continue;
                        string text = DescribeEvent(ev);
                        if (string.IsNullOrEmpty(text)) continue;
                        line = shown == 0 ? text : line + "   ·   " + text;
                        shown++;
                    }
                    _ticker.text = line;
                }
            }

            if (_phaseText != null)
            {
                string phase;
                switch (s.Phase)
                {
                    case MatchPhase.HalfTime: phase = "HALF TIME"; break;
                    case MatchPhase.Finished: phase = "FULL TIME"; break;
                    case MatchPhase.GoalScored: phase = "GOAL!"; break;
                    case MatchPhase.SevenMetre: phase = "7-METRE THROW"; break;
                    case MatchPhase.FreeThrow: phase = "FREE THROW"; break;
                    case MatchPhase.ThrowIn: phase = "THROW-IN"; break;
                    case MatchPhase.GoalKeeperThrow: phase = "GOALKEEPER THROW"; break;
                    case MatchPhase.ThrowOff: phase = "THROW-OFF"; break;
                    default:
                        phase = _game.Engine.TeamOf(s.Possession).Name + " in possession";
                        if (_game.Engine.TeamOf(s.Possession).PassiveWarningActive) phase += "  -  passive play warning";
                        break;
                }
                _phaseText.text = phase;
            }

            // touch/keyboard shooting: hold to wind up, release to throw
            if (_shootHold > 0f)
            {
                _shootHold -= Time.deltaTime;
                _game.FeedHumanInput(ReadStick(), Input.GetKey(KeyCode.LeftShift), true);
                if (_shootHold <= 0f) _game.FeedHumanInput(ReadStick(), false, false);
            }
            else if (_game.HumanMode)
            {
                _game.FeedHumanInput(ReadStick(), Input.GetKey(KeyCode.LeftShift), false);
            }
        }

        private static string DescribeEvent(MatchEvent ev)
        {
            string who = ev.Player != null ? "#" + ev.Player.Number + " " + ev.Player.Role : "";
            switch (ev.Type)
            {
                case MatchEventType.Goal: return "GOAL  " + who;
                case MatchEventType.Save: return "SAVE  " + who;
                case MatchEventType.Shot: return "Shot  " + who;
                case MatchEventType.Miss: return "Off target";
                case MatchEventType.Post: return "Off the post";
                case MatchEventType.Block: return "Blocked  " + who;
                case MatchEventType.Steal: return "Ball stolen  " + who;
                case MatchEventType.Foul: return "Foul  " + who;
                case MatchEventType.Warning: return "Warning  " + who;
                case MatchEventType.Suspension: return "2 minutes  " + who;
                case MatchEventType.Disqualification: return "Red card  " + who;
                case MatchEventType.PassivePlayWarning: return "Passive play warning";
                case MatchEventType.PassivePlayCall: return "Passive play - free throw";
                case MatchEventType.SevenMetre: return "7 m throw  " + who;
                case MatchEventType.FreeThrow: return "Free throw";
                case MatchEventType.ThrowIn: return "Throw-in";
                case MatchEventType.GoalKeeperThrow: return "Goalkeeper throw";
                default: return "";
            }
        }

        private Vector2 ReadStick()
        {
            if (_stick != null && _stick.Value.sqrMagnitude > 0.01f) return _stick.Value;

            float x = 0f, y = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
            return new Vector2(x, y);
        }
    }
}
