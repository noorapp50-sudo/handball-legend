using UnityEngine;
using UnityEngine.UI;
using Handball.Core;

namespace Handball.Unity
{
    /// <summary>Scoreboard, clock, half indicator and the on-screen touch controls.</summary>
    public sealed class HudView : MonoBehaviour
    {
        public static HudView Instance { get; private set; }

        private Text _scoreText, _clockText, _phaseText;
        private HandballGame _game;
        private float _shootHold;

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

            Font font = GetFont();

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
            MakeButton(canvasGo.transform, "PLAY / AI", new Vector2(0f, 1f), new Vector2(160f, -70f), new Vector2(260f, 90f), font,
                new Color(0.20f, 0.60f, 0.35f), () => _game.ToggleHumanMode(!_game.HumanMode));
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

        private static void MakeButton(Transform parent, string label, Vector2 anchor, Vector2 offset, Vector2 size,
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

        private static Vector2 ReadStick()
        {
            float x = 0f, y = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
            return new Vector2(x, y);
        }
    }
}
