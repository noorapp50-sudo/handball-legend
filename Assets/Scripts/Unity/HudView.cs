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
        private GameObject _menuRoot;
        private GameObject _resultRoot;
        private Text _resultScore;
        private Text _resultLine;
        private Difficulty _selected = Difficulty.Normal;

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

            _homeText = MakeText(canvasGo.transform, "Home", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-330f, -70f), new Vector2(320f, 90f), 52, TextAnchor.MiddleRight, font, "NILE");
            _awayText = MakeText(canvasGo.transform, "Away", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(330f, -70f), new Vector2(320f, 90f), 52, TextAnchor.MiddleLeft, font, "DELTA");
            _ticker = MakeText(canvasGo.transform, "Ticker", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -150f), new Vector2(1400f, 60f), 30, TextAnchor.MiddleCenter, font, "");
            _scoreText = MakeText(canvasGo.transform, "Score", new Vector2(0f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -70f), new Vector2(900f, 120f), 84, TextAnchor.MiddleCenter, font, "0 - 0");
            _clockText = MakeText(canvasGo.transform, "Clock", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-160f, -70f), new Vector2(300f, 110f), 64, TextAnchor.MiddleRight, font, "30:00");
            _phaseText = MakeText(canvasGo.transform, "Phase", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 150f), new Vector2(1200f, 70f), 40, TextAnchor.MiddleCenter, font, "");

            // touch controls
            MakeButton(canvasGo.transform, "Pass", new Vector2(1f, 0f), new Vector2(-160f, 220f), new Vector2(220f, 120f), font,
                new Color(0.15f, 0.45f, 0.85f), () => PressPass());
            MakeButton(canvasGo.transform, "Shoot", new Vector2(1f, 0f), new Vector2(-160f, 370f), new Vector2(220f, 150f), font,
                new Color(0.85f, 0.35f, 0.15f), () => BeginShoot());
            MakeButton(canvasGo.transform, "Tackle", new Vector2(0f, 0f), new Vector2(170f, 220f), new Vector2(220f, 120f), font,
                new Color(0.30f, 0.30f, 0.34f), () => PressTackle());
            _stick = TouchStick.Create(canvasGo.transform, new Vector2(0f, 0f), new Vector2(210f, 210f), 300f, font);
            MakeButton(canvasGo.transform, "CAM", new Vector2(0f, 1f), new Vector2(160f, -170f), new Vector2(260f, 90f), font,
                new Color(0.25f, 0.35f, 0.55f), () => { _game.CameraMode = (_game.CameraMode + 1) % 5; RefreshCameraLabel(); });
            _cameraLabel = MakeText(canvasGo.transform, "CameraLabel", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(160f, -235f), new Vector2(260f, 50f), 26, TextAnchor.MiddleCenter, font, "BROADCAST");
            _cameraLabel.color = new Color(0.80f, 0.86f, 0.95f);
            _modeButton = MakeButton(canvasGo.transform, "AI", new Vector2(0f, 1f), new Vector2(160f, -70f), new Vector2(260f, 90f), font,
                new Color(0.20f, 0.60f, 0.35f), () => { _game.CycleControlMode(); RefreshModeLabel(); });

            BuildMenu(canvasGo.transform, font);
            BuildResult(canvasGo.transform, font);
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
            if (_game != null) _game.Started = false;   // freeze the match while the menu is up
            if (_menuRoot != null) _menuRoot.SetActive(true);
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
            _resultLine.text = h == a ? "Draw" : (h > a ? _game.Engine.Home.Name + " win" : _game.Engine.Away.Name + " win");
        }

        /// <summary>The opening menu: title, difficulty and start. Nothing simulates until Start.</summary>
        private void BuildMenu(Transform parent, Font font)
        {
            // the last chosen difficulty comes back next launch
            _selected = (Difficulty)PlayerPrefs.GetInt(PrefDifficulty, (int)Difficulty.Normal);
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
                new Vector2(0f, 300f), new Vector2(1400f, 140f), 96, TextAnchor.MiddleCenter, font, "HANDBALL LEGEND");
            MakeText(panelGo.transform, "Sub", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 205f), new Vector2(1200f, 60f), 34, TextAnchor.MiddleCenter, font,
                "IHF rules · 3 control modes · 5 cameras");

            MakeText(panelGo.transform, "DiffLabel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 110f), new Vector2(900f, 50f), 32, TextAnchor.MiddleCenter, font, "DIFFICULTY");

            MakeButton(panelGo.transform, "EASY", new Vector2(0.5f, 0.5f), new Vector2(-320f, 20f), new Vector2(260f, 90f), font,
                new Color(0.18f, 0.45f, 0.30f), () => SelectDifficulty(Difficulty.Easy));
            MakeButton(panelGo.transform, "NORMAL", new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(260f, 90f), font,
                new Color(0.20f, 0.40f, 0.65f), () => SelectDifficulty(Difficulty.Normal));
            MakeButton(panelGo.transform, "HARD", new Vector2(0.5f, 0.5f), new Vector2(320f, 20f), new Vector2(260f, 90f), font,
                new Color(0.60f, 0.25f, 0.20f), () => SelectDifficulty(Difficulty.Hard));

            MakeButton(panelGo.transform, "START MATCH", new Vector2(0.5f, 0.5f), new Vector2(0f, -130f), new Vector2(520f, 120f), font,
                new Color(0.85f, 0.55f, 0.10f), () => StartFromMenu());
        }

        private void SelectDifficulty(Difficulty d)
        {
            _selected = d;
            PlayerPrefs.SetInt(PrefDifficulty, (int)d);
            PlayerPrefs.Save();
        }

        private void StartFromMenu()
        {
            if (_game == null) return;
            PlayerPrefs.SetInt(PrefDifficulty, (int)_selected);
            PlayerPrefs.Save();
            _game.StartGame(_selected);
            if (_menuRoot != null) _menuRoot.SetActive(false);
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
