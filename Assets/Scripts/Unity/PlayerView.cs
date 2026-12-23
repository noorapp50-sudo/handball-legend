using UnityEngine;
using Handball.Core;

namespace Handball.Unity
{
    /// <summary>
    /// A jointed player rig built from primitives: hips, spine, chest, neck, head, two-segment arms and
    /// legs, kit colours, socks and shoes, animated procedurally from the simulation state.
    /// No external assets, so the game ships without downloads, and a rigged model can replace it later
    /// by swapping this component.
    /// </summary>
    public sealed class PlayerView : MonoBehaviour
    {
        public Player Model;

        private Transform _hips, _spine, _chest, _neck, _head;
        private Transform _shoulderL, _upperArmL, _forearmL, _handL;
        private Transform _shoulderR, _upperArmR, _forearmR, _handR;
        private Transform _thighL, _shinL, _footL;
        private Transform _thighR, _shinR, _footR;

        private float _phase;
        // each player runs off his own clock and amplitude, so the team does not march in step
        private float _idPhase;
        private float _idGain = 1f;
        private bool _phaseStarted;
        private float _armSwing;
        private float _kneeLift;
        private float armSwingCache;
        private float armRaiseCache;
        // 0 = normal arm cycle, 1 = the arm cocked back for a throw. Blended, not switched, so the arm
        // travels instead of snapping.
        private float _cockCache;
        private float _lean, _twist;

        // body animation state that has to survive between frames
        private float _yaw;
        private bool _yawStarted;
        private bool _wasAirborne;
        private float _landTimer;
        private float _lateralRoll;

        // a real rigged body, when one was loaded; the primitive body is hidden behind it
        private BoneRig _rig;
        // a soft blob under the feet: on a web build a second shadow-casting light is not worth its frame
        // time, and without any shadow a man reads as a sticker pasted on the floor
        private Transform _shadow;
        private static Texture2D _shadowTex;
        private static Material _shadowMat;
        private Transform _body;
        private Transform _bodyRoot;

        /// <summary>The colour of this player's shirt, kept so the rigged body can be tinted to match.</summary>
        public Color ShirtColor = Color.white;
        /// <summary>The shorts colour, for a body split into a shirt and a shorts material.</summary>
        public Color ShortsColor = Color.white;

        public static PlayerView Create(Player model, Transform parent, Color shirt, Color shorts)
        {
            var go = new GameObject("Player " + model.Number + " " + model.Role);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<PlayerView>();
            view.Model = model;
            view.ShirtColor = shirt;
            view.ShortsColor = shorts;
            view.Build(shirt, shorts);
            return view;
        }

        private static Texture2D ShadowTexture()
        {
            if (_shadowTex != null) return _shadowTex;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // solid in the middle, gone by the rim: the soft edge is what makes it read as a shadow
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * 0.85f;
                    tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
                }
            }
            tex.Apply();
            _shadowTex = tex;
            return tex;
        }

        private static Material ShadowMaterial()
        {
            if (_shadowMat != null) return _shadowMat;
            var m = new Material(MatchShader.Lit);
            m.name = "BlobShadow";
            m.mainTexture = ShadowTexture();
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", ShadowTexture());
            Color black = new Color(0f, 0f, 0f, 1f);
            m.color = black;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", black);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            // URP Lit only blends when it is told it is transparent; the keywords and the blend state are
            // what the inspector would set. If this shader does not expose them the shadow stays opaque and
            // a flat dark disc, which still reads as a shadow from the stands.
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHATEST_ON");
                m.renderQueue = 3000;
            }
            _shadowMat = m;
            return m;
        }

        private static Material Mat(Color c)
        {
            Shader shader = MatchShader.Lit;
            var m = new Material(shader);
            m.color = c;
            return m;
        }

        private static Transform Part(Transform parent, PrimitiveType shape, string name, Vector3 localPos,
            Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(go.GetComponent<Collider>());
            return go.transform;
        }

        private void BuildShadow()
        {
            if (_shadow != null) return;
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Shadow";
            Object.Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = new Vector3(0f, 0.015f, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(1.25f, 1.25f, 1f);
            var r = quad.GetComponent<Renderer>();
            r.sharedMaterial = ShadowMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _shadow = quad.transform;
        }

        private void Build(Color shirtColor, Color shortsColor)
        {
            BuildShadow();
            // every player gets his own skin tone and boots, and the rig is scaled to his real height
            float[] tones = { 0.36f, 0.45f, 0.55f, 0.63f, 0.72f, 0.80f };
            int playerId = Model != null ? Model.Id : 0;
            if (playerId < 0) playerId = -playerId;
            float tone = tones[playerId % tones.Length];
            Color skinColor = new Color(0.35f + tone * 0.55f, 0.26f + tone * 0.42f, 0.20f + tone * 0.34f);
            Color bootColor = Model != null && Model.Id % 3 == 0 ? new Color(0.85f, 0.15f, 0.15f)
                            : Model != null && Model.Id % 3 == 1 ? new Color(0.95f, 0.95f, 0.95f)
                            : new Color(0.10f, 0.10f, 0.12f);

            float heightScale = Model != null ? Model.Height / 1.90f : 1f;

            // body build by role, so the seven do not look like seven copies: pivots carry weight and
            // muscle, wings are lean, the backs are tall and long-limbed
            float build = 1f;
            if (Model != null)
            {
                switch (Model.Role)
                {
                    case PlayerRole.Pivot: build = 1.10f; break;
                    case PlayerRole.LeftWing:
                    case PlayerRole.RightWing: build = 0.94f; break;
                    case PlayerRole.LeftBack:
                    case PlayerRole.RightBack: build = 1.02f; break;
                    default: build = 1f; break;
                }
            }
            transform.localScale = new Vector3(heightScale * build, heightScale, heightScale * build);

            Material shirt = Mat(shirtColor);
            Material shorts = Mat(shortsColor);
            Material skin = Mat(skinColor);
            Material sock = Mat(Color.Lerp(shirtColor, Color.white, 0.55f));
            Material shoe = Mat(bootColor);
            Material hair = Mat(new Color(0.10f, 0.08f, 0.07f));
            Material glove = Mat(new Color(0.85f, 0.85f, 0.85f));

            // heights are real: a 1.90 m player, hips at 0.98 m
            _hips = Part(transform, PrimitiveType.Cube, "Hips", new Vector3(0f, 0.98f, 0f),
                new Vector3(0.30f, 0.20f, 0.20f), shorts);

            _spine = Part(_hips, PrimitiveType.Capsule, "Spine", new Vector3(0f, 0.18f, 0f),
                new Vector3(0.34f, 0.28f, 0.22f), shirt);
            _chest = Part(_spine, PrimitiveType.Capsule, "Chest", new Vector3(0f, 0.24f, 0f),
                new Vector3(0.40f, 0.26f, 0.24f), shirt);
            _neck = Part(_chest, PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.22f, 0f),
                new Vector3(0.10f, 0.05f, 0.10f), skin);
            _head = Part(_neck, PrimitiveType.Sphere, "Head", new Vector3(0f, 0.14f, 0f),
                new Vector3(0.21f, 0.24f, 0.21f), skin);
            // hair colour varies with the player, and about one in five has a beard
            Color hairTone = (playerId % 4 == 0) ? new Color(0.22f, 0.15f, 0.09f)
                           : (playerId % 4 == 1) ? new Color(0.08f, 0.07f, 0.06f)
                           : (playerId % 4 == 2) ? new Color(0.35f, 0.24f, 0.13f)
                           : new Color(0.12f, 0.10f, 0.09f);
            hair = Mat(hairTone);

            Part(_head, PrimitiveType.Sphere, "Hair", new Vector3(0f, 0.05f, -0.01f),
                new Vector3(1.02f, 0.75f, 1.02f), hair);

            // face: brow ridge, eyes and a nose, so the head is not a blank ball
            Material eyeWhite = Mat(new Color(0.92f, 0.92f, 0.90f));
            Material eyeDark = Mat(new Color(0.06f, 0.05f, 0.05f));
            Part(_head, PrimitiveType.Cube, "Brow", new Vector3(0.085f, 0.045f, 0f),
                new Vector3(0.04f, 0.022f, 0.155f), hair);
            for (int e = -1; e <= 1; e += 2)
            {
                Part(_head, PrimitiveType.Sphere, "Eye" + e, new Vector3(0.088f, 0.012f, e * 0.048f),
                    new Vector3(0.05f, 0.032f, 0.032f), eyeWhite);
                Part(_head, PrimitiveType.Sphere, "Pupil" + e, new Vector3(0.104f, 0.012f, e * 0.048f),
                    new Vector3(0.022f, 0.020f, 0.020f), eyeDark);
            }
            Part(_head, PrimitiveType.Cube, "Nose", new Vector3(0.098f, -0.012f, 0f),
                new Vector3(0.05f, 0.055f, 0.035f), skin);

            if (playerId % 5 == 0)
            {
                Part(_head, PrimitiveType.Cube, "Beard", new Vector3(0.075f, -0.062f, 0f),
                    new Vector3(0.055f, 0.070f, 0.150f), hair);
            }

            // arms: shoulder -> upper arm -> elbow -> forearm -> hand
            _shoulderL = Part(_chest, PrimitiveType.Cube, "ShoulderL", new Vector3(0f, 0.16f, -0.22f),
                new Vector3(0.14f, 0.14f, 0.14f), shirt);
            _upperArmL = Part(_shoulderL, PrimitiveType.Capsule, "UpperArmL", new Vector3(0f, -0.15f, 0f),
                new Vector3(0.11f, 0.16f, 0.11f), skin);
            _forearmL = Part(_upperArmL, PrimitiveType.Capsule, "ForearmL", new Vector3(0f, -0.28f, 0f),
                new Vector3(0.095f, 0.15f, 0.095f), skin);
            _handL = Part(_forearmL, PrimitiveType.Cube, "HandL", new Vector3(0f, -0.26f, 0f),
                new Vector3(0.09f, 0.12f, 0.07f), Model != null && Model.IsGoalkeeper ? glove : skin);

            _shoulderR = Part(_chest, PrimitiveType.Cube, "ShoulderR", new Vector3(0f, 0.16f, 0.22f),
                new Vector3(0.14f, 0.14f, 0.14f), shirt);
            _upperArmR = Part(_shoulderR, PrimitiveType.Capsule, "UpperArmR", new Vector3(0f, -0.15f, 0f),
                new Vector3(0.11f, 0.16f, 0.11f), skin);
            _forearmR = Part(_upperArmR, PrimitiveType.Capsule, "ForearmR", new Vector3(0f, -0.28f, 0f),
                new Vector3(0.095f, 0.15f, 0.095f), skin);
            _handR = Part(_forearmR, PrimitiveType.Cube, "HandR", new Vector3(0f, -0.26f, 0f),
                new Vector3(0.09f, 0.12f, 0.07f), Model != null && Model.IsGoalkeeper ? glove : skin);

            // legs: hip -> thigh -> knee -> shin -> foot
            _thighL = Part(_hips, PrimitiveType.Capsule, "ThighL", new Vector3(0f, -0.22f, -0.10f),
                new Vector3(0.15f, 0.22f, 0.15f), skin);
            _shinL = Part(_thighL, PrimitiveType.Capsule, "ShinL", new Vector3(0f, -0.44f, 0f),
                new Vector3(0.12f, 0.20f, 0.12f), sock);
            _footL = Part(_shinL, PrimitiveType.Cube, "FootL", new Vector3(0f, -0.42f, 0.05f),
                new Vector3(0.11f, 0.08f, 0.26f), shoe);

            _thighR = Part(_hips, PrimitiveType.Capsule, "ThighR", new Vector3(0f, -0.22f, 0.10f),
                new Vector3(0.15f, 0.22f, 0.15f), skin);
            _shinR = Part(_thighR, PrimitiveType.Capsule, "ShinR", new Vector3(0f, -0.44f, 0f),
                new Vector3(0.12f, 0.20f, 0.12f), sock);
            _footR = Part(_shinR, PrimitiveType.Cube, "FootR", new Vector3(0f, -0.42f, 0.05f),
                new Vector3(0.11f, 0.08f, 0.26f), shoe);

            // kit detail that reads at television distance: knee pads, sock bands, wristbands, a sleeve cuff
            // and a captain's armband on one player of each side
            Material pad = Mat(Color.Lerp(shortsColor, Color.black, 0.35f));
            Material band = Mat(Color.Lerp(shirtColor, Color.white, 0.65f));
            Material tape = Mat(new Color(0.92f, 0.92f, 0.90f));

            Part(_shinL, PrimitiveType.Cube, "KneePadL", new Vector3(0f, 0.06f, 0.02f), new Vector3(0.145f, 0.10f, 0.13f), pad);
            Part(_shinR, PrimitiveType.Cube, "KneePadR", new Vector3(0f, 0.06f, 0.02f), new Vector3(0.145f, 0.10f, 0.13f), pad);
            Part(_shinL, PrimitiveType.Cube, "SockBandL", new Vector3(0f, -0.10f, 0.01f), new Vector3(0.135f, 0.045f, 0.135f), band);
            Part(_shinR, PrimitiveType.Cube, "SockBandR", new Vector3(0f, -0.10f, 0.01f), new Vector3(0.135f, 0.045f, 0.135f), band);
            Part(_forearmL, PrimitiveType.Cube, "WristL", new Vector3(0f, -0.20f, 0f), new Vector3(0.105f, 0.045f, 0.105f), tape);
            Part(_forearmR, PrimitiveType.Cube, "WristR", new Vector3(0f, -0.20f, 0f), new Vector3(0.105f, 0.045f, 0.105f), tape);
            Part(_upperArmL, PrimitiveType.Cube, "SleeveL", new Vector3(0f, -0.02f, 0f), new Vector3(0.125f, 0.09f, 0.125f), shirt);
            Part(_upperArmR, PrimitiveType.Cube, "SleeveR", new Vector3(0f, -0.02f, 0f), new Vector3(0.125f, 0.09f, 0.125f), shirt);

            if (Model != null && Model.Number % 10 == 1)
            {
                Material armband = Mat(new Color(0.95f, 0.80f, 0.15f));
                Part(_upperArmL, PrimitiveType.Cube, "Armband", new Vector3(0f, 0.02f, 0f), new Vector3(0.13f, 0.055f, 0.13f), armband);
            }
        }

        /// <summary>Called every frame after the simulation step.</summary>
        public void Sync(float dt)
        {
            if (Model == null) return;
            transform.position = new Vector3(Model.Position.X, 0f, Model.Position.Z);

            // a body turns, it does not snap: ease the yaw towards the facing the simulation gives us
            float targetYaw = -Model.Facing * Mathf.Rad2Deg + 90f;
            if (!_yawStarted) { _yaw = targetYaw; _yawStarted = true; }
            _yaw = Mathf.LerpAngle(_yaw, targetYaw, 1f - Mathf.Exp(-11f * dt));
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);

            if (!_phaseStarted)
            {
                _phaseStarted = true;
                int id = Model.Id < 0 ? -Model.Id : Model.Id;
                _idPhase = (id * 0.618034f) % 1f;          // golden-ratio spread: no two players in step
                _idGain = 0.9f + ((id * 7) % 5) * 0.05f;   // 0.90 .. 1.10
                _phase = _idPhase * Mathf.PI * 2f;
            }

            if (_shadow != null)
            {
                // the shadow stays on the floor while he is in the air, and tightens as he rises
                float air = Mathf.Clamp01(Model.Position.Y / 1.2f);
                float s = 1.25f * (1f - 0.35f * air);
                _shadow.localScale = new Vector3(s, s, 1f);
                _shadow.localPosition = new Vector3(0f, 0.015f, 0f);
            }

            float speed = Model.Velocity.LengthXZ;
            bool moving = speed > 0.35f;
            // a tired player takes shorter, slower strides
            float tired = 1f - Mathf.Clamp01(Model.Stamina);
            _phase += dt * (3.2f + speed * 1.9f) * (1f - 0.14f * tired);

            float stride = moving ? Mathf.Clamp(speed / 5.5f, 0.3f, 1f) : 0f;
            stride *= (1f - 0.12f * tired) * _idGain;
            // standing still is a stance, not a mannequin: this is the weight that the idle pose uses
            float idle = moving ? 0f : 1f;

            // landing: a jump shot or a dive ends in a crouch that absorbs the impact
            if (Model.State == PlayerState.Airborne)
            {
                _wasAirborne = true;
            }
            else if (_wasAirborne)
            {
                _wasAirborne = false;
                _landTimer = 0.22f;
            }
            if (_landTimer > 0f) _landTimer = Mathf.Max(0f, _landTimer - dt);
            float crouch = Mathf.Sin(Mathf.Clamp01(_landTimer / 0.22f) * Mathf.PI) * 0.16f;

            // lean into a change of direction: roll the body away from the turn
            Vector3 localVel = transform.InverseTransformDirection(new Vector3(Model.Velocity.X, 0f, Model.Velocity.Z));
            float rollTarget = Mathf.Clamp(-localVel.x * 2.0f, -13f, 13f) * stride;
            _lateralRoll = Mathf.Lerp(_lateralRoll, rollTarget, 1f - Mathf.Exp(-7f * dt));
            float swing = Mathf.Sin(_phase) * 58f * stride;
            float knee = Mathf.Max(0f, Mathf.Sin(_phase + 0.6f)) * 85f * stride;

            // shooting wind-up and blocking override the arm cycle
            float armTarget = -swing * 0.95f;
            float armRaise = 0f;
            switch (Model.State)
            {
                case PlayerState.WindUp:
                    // armRaise lowers the roll that hangs the arm, so a big value does not raise the arm:
                    // it splays it out to the side. The swing term alone poses a throwing arm.
                    _armSwing = Mathf.Lerp(_armSwing, -105f, dt * 9f);
                    armRaise = 0f;
                    break;
                case PlayerState.Blocking:
                    _armSwing = Mathf.Lerp(_armSwing, -150f, dt * 8f);
                    armRaise = 20f;
                    break;
                case PlayerState.Carry:
                case PlayerState.Dribble:
                    _armSwing = Mathf.Lerp(_armSwing, -45f, dt * 6f);
                    break;
                case PlayerState.Idle:
                    // a goalkeeper stands with his arms out, ready; an outfielder lets them hang
                    _armSwing = Mathf.Lerp(_armSwing, Model.IsGoalkeeper ? -28f : -8f, dt * 5f);
                    armRaise = Model.IsGoalkeeper ? 42f : 0f;
                    break;
                case PlayerState.Airborne:
                    // the jump shot: the shooting arm up and back, the body stretched
                    _armSwing = Mathf.Lerp(_armSwing, -120f, dt * 12f);
                    armRaise = 0f;
                    break;
                case PlayerState.Passing:
                    _armSwing = Mathf.Lerp(_armSwing, 35f, dt * 14f);
                    armRaise = 0f;
                    break;
                case PlayerState.Celebrating:
                    _armSwing = Mathf.Lerp(_armSwing, -160f, dt * 7f);
                    armRaise = 0f;
                    break;
                case PlayerState.Fallen:
                    _armSwing = Mathf.Lerp(_armSwing, -30f, dt * 8f);
                    break;
                default:
                    _armSwing = Mathf.Lerp(_armSwing, armTarget, dt * 9f);
                    break;
            }

            armSwingCache = _armSwing;
            armRaiseCache = armRaise;
            bool cocked = Model.State == PlayerState.WindUp || Model.State == PlayerState.Airborne;
            _cockCache = Mathf.Lerp(_cockCache, cocked ? 1f : 0f, 1f - Mathf.Exp(-9f * dt));

            if (_thighL != null && Model.State == PlayerState.Airborne)
            {
                // legs tucked under the body in flight, then the landing leg reaches for the floor
                _thighL.localRotation = Quaternion.Euler(-38f, 0f, 0f);
                _thighR.localRotation = Quaternion.Euler(-14f, 0f, 0f);
                _shinL.localRotation = Quaternion.Euler(62f, 0f, 0f);
                _shinR.localRotation = Quaternion.Euler(30f, 0f, 0f);
                _footL.localRotation = Quaternion.Euler(-16f, 0f, 0f);
                _footR.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            }
            else if (_thighL != null)
            {
                // the crouch bends both knees and drops the hips, the way a landing is absorbed
                float crouchBend = crouch * 220f;
                _thighL.localRotation = Quaternion.Euler(swing - crouchBend * 0.45f, 0f, 0f);
                _thighR.localRotation = Quaternion.Euler(-swing - crouchBend * 0.45f, 0f, 0f);
                _shinL.localRotation = Quaternion.Euler(knee + crouchBend, 0f, 0f);
                _shinR.localRotation = Quaternion.Euler(Mathf.Max(0f, Mathf.Sin(_phase + 3.7f)) * 55f * stride + crouchBend, 0f, 0f);
                _footL.localRotation = Quaternion.Euler(-knee * 0.35f - crouchBend * 0.5f, 0f, 0f);
                _footR.localRotation = Quaternion.Euler(-crouchBend * 0.5f, 0f, 0f);
            }

            if (_shoulderL != null)
            {
                armRaise -= 14f * tired;                     // hands drop as the legs go
                _shoulderL.localRotation = Quaternion.Euler(_armSwing, 0f, armRaise);
                _shoulderR.localRotation = Quaternion.Euler(-_armSwing * 0.9f, 0f, -armRaise);
                _forearmL.localRotation = Quaternion.Euler(Mathf.Abs(_armSwing) * 0.25f + 12f, 0f, 0f);
                _forearmR.localRotation = Quaternion.Euler(Mathf.Abs(_armSwing) * 0.25f + 12f, 0f, 0f);
            }

            // a goalkeeper in the air is diving: roll the whole body towards the ball side
            if (Model.IsGoalkeeper && Model.State == PlayerState.Airborne)
            {
                float dive = Model.Velocity.Z >= 0f ? -1f : 1f;
                _hips.localRotation = Quaternion.Euler(0f, 0f, dive * 38f);
                _hips.localPosition = new Vector3(0f, 1.05f, 0f);
            }
            else if (_hips != null)
            {
                _hips.localRotation = Quaternion.identity;
            }

            if (_spine != null)
            {
                // lean into the run, twist the shoulders against the legs, and keep the head level
                float lean = moving ? Mathf.Clamp(speed * 3.4f, 0f, 22f) : 7f;
                lean += 9f * tired + crouch * 90f;          // tired players hunch, landings fold forward
                float twist = Mathf.Sin(_phase) * 6f * stride;
                _spine.localRotation = Quaternion.Euler(lean, twist, _lateralRoll);
                _chest.localRotation = Quaternion.Euler(-lean * 0.45f, -twist * 0.6f, 0f);
                _neck.localRotation = Quaternion.Euler(-lean * 0.55f, -twist * 0.4f, 0f);
                _lean = lean;
                _twist = twist;

                // a real stride drops the hips at mid-stance and lifts them at push-off
                float bob = -Mathf.Abs(Mathf.Cos(_phase)) * 0.045f * stride;
                _hips.localPosition = new Vector3(0f, 0.98f + bob - crouch, 0f);
            }

            // a goalkeeper in his stance rocks gently side to side, weight on the balls of his feet
            if (Model.IsGoalkeeper && !moving && Model.State != PlayerState.Airborne)
            {
                float rock = Mathf.Sin(_phase * 0.6f) * 2.5f;
                _hips.localRotation = Quaternion.Euler(0f, 0f, rock);
                _thighL.localRotation = Quaternion.Euler(-6f, 0f, 0f);
                _thighR.localRotation = Quaternion.Euler(-6f, 0f, 0f);
                _shinL.localRotation = Quaternion.Euler(14f, 0f, 0f);
                _shinR.localRotation = Quaternion.Euler(14f, 0f, 0f);
            }

            if (_rig != null) ApplyRig(swing, knee, crouch, _lean, _twist, stride, moving, tired);
        }

        /// <summary>
        /// Put a loaded model on this player and hide the primitive body. The rig is scaled to the
        /// player's real height and its feet stay on the floor, because the model's origin is at the feet.
        /// </summary>
        public void AttachModel(GameObject template, float heightScale)
        {
            AttachModel(template, heightScale, Color.white, Color.white);
        }

        /// <summary>
        /// Tints the clothing material towards the team colour. A Rocketbox body carries two materials:
        /// skin and head on one, clothes on the other, so tinting only the clothes gives a team kit while
        /// the face and the hands keep their real skin tone.
        /// </summary>
        public void AttachModel(GameObject template, float heightScale, Color shirtColor, Color shortsColor)
        {
            if (template == null || _rig != null) return;
            _body = Instantiate(template, transform).transform;
            _body.name = "Body";
            _body.localPosition = Vector3.zero;
            _body.localRotation = Quaternion.identity;
            _body.localScale = Vector3.one * heightScale;
            _body.gameObject.SetActive(true);
            _rig = new BoneRig(_body);
            _bodyRoot = _body;

            // the blocky body is scaffolding now: keep its animation code running, hide its skin
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(_body)) r.enabled = false;

            TintKit(_body, shirtColor, shortsColor);
        }

        public bool HasBody => _rig != null;

        /// <summary>
        /// Colours the garment materials of a split body: shirt one colour, shorts another, and the skin, the
        /// bare legs and the face untouched. A body that was not split has no such materials and falls back to
        /// the single tint, so an old asset still shows a team colour.
        /// </summary>
        private static void TintKit(Transform body, Color shirtColor, Color shortsColor)
        {
            bool split = false;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    string n = m.name.ToLowerInvariant();
                    if (n.Contains("shirt"))
                    {
                        Apply(m, shirtColor);
                        split = true;
                    }
                    else if (n.Contains("short"))
                    {
                        Apply(m, shortsColor);
                        split = true;
                    }
                }
                r.materials = mats;
            }
            if (!split) TintClothes(body, shirtColor);
        }

        private static void Apply(Material m, Color c)
        {
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }

        private static void TintClothes(Transform body, Color kitColor)
        {
            var tint = Color.Lerp(Color.white, kitColor, 0.62f);
            tint.a = 1f;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    string n = m.name.ToLowerInvariant();
                    if (n.Contains("body") || n.Contains("cloth") || n.Contains("shirt"))
                    {
                        m.color = tint;
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
                    }
                }
            }
        }

        /// <summary>
        /// The same motion, expressed on a humanoid skeleton. Arms hang at 72 degrees from the T-pose
        /// (the Rocketbox rest pose), knees bend positive, and a forward stride is negative pitch.
        /// Signs were checked by rendering the poses offline before wiring them here.
        /// </summary>
        private void ApplyRig(float swing, float knee, float crouch, float lean, float twist, float stride, bool moving, float tired)
        {
            if (_rig == null) return;

            // Standing still is a stance, not a rest pose: knees bent, weight low, a slow shift from foot to
            // foot and a breath in the chest, so a team waiting for the ball is not a row of statues.
            float idle = moving ? 0f : 1f;
            float sway = Mathf.Sin(_phase * 0.55f + _idPhase * 6.2832f);
            float breath = Mathf.Sin(_phase * 0.9f + _idPhase * 3.1416f);
            float idleKnee = idle * (13f + sway * 2.5f) * (Model.IsGoalkeeper ? 2.2f : 1f);
            float idleDrop = idle * (0.05f + sway * 0.008f) * (Model.IsGoalkeeper ? 1.8f : 1f);

            // hips carry the bob of the stride, the drop of a landing and the weight of the stance
            float bob = -Mathf.Abs(Mathf.Cos(_phase)) * 0.05f * stride - crouch - idleDrop;
            _bodyRoot.localPosition = new Vector3(0f, bob, 0f);

            float dive = 0f;
            if (Model.IsGoalkeeper && Model.State == PlayerState.Airborne)
                dive = Model.Velocity.Z >= 0f ? -40f : 40f;
            _rig.Pose(Biped.Hips, 0f, 0f, dive + _lateralRoll * 0.35f);

            _rig.Pose(Biped.Spine, lean * 0.55f + breath * 0.9f, twist, _lateralRoll * 0.5f + sway * 1.6f);
            _rig.Pose(Biped.Chest, -lean * 0.25f, -twist * 0.5f, 0f);
            _rig.Pose(Biped.Neck, -lean * 0.45f, -twist * 0.35f, 0f);

            // legs: negative pitch swings the thigh forward, positive knee bends the calf back
            _rig.Pose(Biped.ThighL, -swing - idleKnee * 0.45f, 0f, -3f);
            _rig.Pose(Biped.ThighR, swing - idleKnee * 0.45f, 0f, 3f);
            _rig.Pose(Biped.CalfL, knee + idleKnee, 0f, 0f);
            _rig.Pose(Biped.CalfR, Mathf.Max(0f, Mathf.Sin(_phase + 3.7f)) * 85f * stride + crouch * 120f + idleKnee, 0f, 0f);
            _rig.Pose(Biped.FootL, -knee * 0.3f, 0f, 0f);
            _rig.Pose(Biped.FootR, -crouch * 60f, 0f, 0f);

            // arms: the Rocketbox rest pose is an A-pose, the arm already 44 degrees below horizontal,
            // so only about 34 more degrees brings it straight down beside the body. Rotating further
            // swings it across the chest, which is what a 72 degree guess looked like.
            float raise = Mathf.Clamp(armRaiseCache, -40f, 110f);
            float down = 34f - raise * 0.55f;
            _rig.Pose(Biped.UpperArmL, armSwingCache * 0.55f - 6f, 0f, -down);
            _rig.Pose(Biped.UpperArmR, -armSwingCache * 0.5f - 6f, 0f, down);
            float elbow = 10f + Mathf.Abs(armSwingCache) * 0.16f + (tired * 8f) + idle * 12f;
            _rig.Pose(Biped.ForearmL, -elbow, 0f, 0f);
            _rig.Pose(Biped.ForearmR, -elbow, 0f, 0f);
            // the wrist takes back most of the elbow bend, so the hand hangs instead of sticking out
            _rig.Pose(Biped.HandL, elbow * 0.7f, 0f, 0f);
            _rig.Pose(Biped.HandR, elbow * 0.7f, 0f, 0f);

            // A goalkeeper's ready stance: knees already loaded above, upper arms out from the body
            // but folded hard at the elbow, so the gloves sit in front of him at waist height. The old
            // idle held both arms nearly straight and low, which read as a scarecrow. Blended out while
            // he is diving (Airborne) or winding up to throw.
            if (Model.IsGoalkeeper && Model.State != PlayerState.Airborne && _cockCache < 0.99f)
            {
                float k = 1f - Mathf.Clamp01(_cockCache);
                _rig.Pose(Biped.UpperArmL, Mathf.Lerp(armSwingCache * 0.55f - 6f, -14f, k), 0f, Mathf.Lerp(-down, -4f, k));
                _rig.Pose(Biped.UpperArmR, Mathf.Lerp(-armSwingCache * 0.5f - 6f, -14f, k), 0f, Mathf.Lerp(down, 4f, k));
                _rig.Pose(Biped.ForearmL, Mathf.Lerp(-elbow, -78f, k), 0f, 0f);
                _rig.Pose(Biped.ForearmR, Mathf.Lerp(-elbow, -78f, k), 0f, 0f);
                _rig.Pose(Biped.HandL, Mathf.Lerp(elbow * 0.7f, 20f, k), 0f, 0f);
                _rig.Pose(Biped.HandR, Mathf.Lerp(elbow * 0.7f, 20f, k), 0f, 0f);
            }

            // the cocked throwing arm, blended over the cycle: the right arm back and up with the elbow
            // high, the left arm forward for balance. Values were checked by rendering the pose offline.
            if (_cockCache > 0.01f)
            {
                float c = _cockCache;
                // The wind-up: the elbow is driven back behind the shoulder line and the forearm trails
                // behind the head, so the hand sits above and slightly behind the ear while the chest
                // turns away from the target. 140 put the arm straight up behind him; 115 keeps the
                // elbow back and brings the hand down to ear height.
                _rig.Pose(Biped.UpperArmR, Mathf.Lerp(-armSwingCache * 0.5f - 6f, 115f, c), 0f,
                    Mathf.Lerp(down, 30f, c));
                _rig.Pose(Biped.ForearmR, Mathf.Lerp(-elbow, -100f, c), 0f, 0f);
                _rig.Pose(Biped.UpperArmL, Mathf.Lerp(armSwingCache * 0.55f - 6f, 45f, c), 0f,
                    Mathf.Lerp(-down, -50f, c));
                _rig.Pose(Biped.ForearmL, Mathf.Lerp(-elbow, -70f, c), 0f, 0f);
            }
        }
    }
}
