using UnityEngine;
using Handball.Core;

namespace Handball.Unity
{
    /// <summary>
    /// Builds the 40 x 20 m court, the goals and every line from the IHF dimensions in HandballSpec.
    /// Nothing here is hand-placed: all geometry is generated from the rule book numbers.
    /// </summary>
    public static class CourtBuilder
    {
        public static Transform Root;
        public static readonly System.Collections.Generic.List<Transform> Crowd = new System.Collections.Generic.List<Transform>();
        public static Material FloorMat, AreaMat, LineMat, GoalMat, NetMat;

        private const float LineY = 0.012f;

        public static void Build()
        {
            Root = new GameObject("Court").transform;

            FloorMat = Mat(new Color(0.62f, 0.30f, 0.16f));      // wooden floor
            AreaMat = Mat(new Color(0.16f, 0.34f, 0.62f));       // goal areas in the contrast colour
            LineMat = Mat(new Color(0.95f, 0.95f, 0.93f));       // white lines
            GoalMat = Mat(new Color(0.92f, 0.92f, 0.92f));       // posts
            NetMat = Mat(new Color(0.85f, 0.85f, 0.85f), 0.45f);

            BuildFloor();
            BuildGoalAreas();
            BuildLines();
            BuildGoal(-1);
            BuildGoal(1);
            BuildArena();
            BuildArenaDetail();
            BuildBench();
        }

        private static Material Mat(Color c, float alpha = 1f)
        {
            Shader shader = MatchShader.Lit;
            var m = new Material(shader);
            m.color = new Color(c.r, c.g, c.b, alpha);
            return m;
        }

        private static void BuildFloor()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(Root, false);
            floor.transform.position = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(HandballSpec.CourtLength, 0.1f, HandballSpec.CourtWidth);
            floor.GetComponent<Renderer>().sharedMaterial = FloorMat;
            Object.Destroy(floor.GetComponent<Collider>());

            // safety zone around the court
            var surround = GameObject.CreatePrimitive(PrimitiveType.Cube);
            surround.name = "SafetyZone";
            surround.transform.SetParent(Root, false);
            surround.transform.position = new Vector3(0f, -0.08f, 0f);
            surround.transform.localScale = new Vector3(HandballSpec.CourtLength + 4f, 0.06f, HandballSpec.CourtWidth + 6f);
            surround.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.20f, 0.22f, 0.25f));
            Object.Destroy(surround.GetComponent<Collider>());
        }

        /// <summary>The two 6 m goal areas, drawn as filled surfaces under the lines.</summary>
        private static void BuildGoalAreas()
        {
            for (int s = -1; s <= 1; s += 2)
            {
                var go = new GameObject("GoalArea" + (s < 0 ? "Home" : "Away"));
                go.transform.SetParent(Root, false);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = AreaMat;

                var mesh = new Mesh();
                var verts = new System.Collections.Generic.List<Vector3>();
                var tris = new System.Collections.Generic.List<int>();
                verts.Add(new Vector3(s * HandballSpec.HalfLength, LineY, 0f));

                const int steps = 24;
                float goalHalf = HandballSpec.GoalWidth * 0.5f;
                float r = HandballSpec.GoalAreaDepth;
                verts.Add(new Vector3(s * (HandballSpec.HalfLength - r), LineY, -goalHalf));
                verts.Add(new Vector3(s * (HandballSpec.HalfLength - r), LineY, goalHalf));

                int ringStart = verts.Count;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    // from +goalHalf around the arc to -goalHalf
                    float ang = Mathf.Lerp(Mathf.PI * 0.5f, -Mathf.PI * 0.5f, t);
                    float x = s * (HandballSpec.HalfLength - r * Mathf.Cos(ang));
                    float z = r * Mathf.Sin(ang);
                    verts.Add(new Vector3(x, LineY, z));
                }

                for (int i = 0; i < steps; i++)
                {
                    int a = ringStart + i, b = ringStart + i + 1;
                    tris.Add(0); tris.Add(a); tris.Add(b);
                }
                tris.Add(0); tris.Add(2); tris.Add(ringStart);
                tris.Add(0); tris.Add(ringStart + steps); tris.Add(1);

                mesh.SetVertices(verts);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mf.mesh = mesh;
            }
        }

        private static void BuildLines()
        {
            // side lines and goal lines
            Line(new Vector3(-HandballSpec.HalfLength, 0f, -HandballSpec.HalfWidth), new Vector3(HandballSpec.HalfLength, 0f, -HandballSpec.HalfWidth), HandballSpec.LineWidth);
            Line(new Vector3(-HandballSpec.HalfLength, 0f, HandballSpec.HalfWidth), new Vector3(HandballSpec.HalfLength, 0f, HandballSpec.HalfWidth), HandballSpec.LineWidth);
            Line(new Vector3(-HandballSpec.HalfLength, 0f, -HandballSpec.HalfWidth), new Vector3(-HandballSpec.HalfLength, 0f, HandballSpec.HalfWidth), HandballSpec.GoalLineWidth);
            Line(new Vector3(HandballSpec.HalfLength, 0f, -HandballSpec.HalfWidth), new Vector3(HandballSpec.HalfLength, 0f, HandballSpec.HalfWidth), HandballSpec.GoalLineWidth);

            // centre line and throw-off circle
            Line(new Vector3(0f, 0f, -HandballSpec.HalfWidth), new Vector3(0f, 0f, HandballSpec.HalfWidth), HandballSpec.LineWidth);
            Circle(Vector3.zero, HandballSpec.ThrowOffCircleRadius, 32, HandballSpec.LineWidth);

            for (int s = -1; s <= 1; s += 2)
            {
                // 6 m goal-area line
                float goalHalf = HandballSpec.GoalWidth * 0.5f;
                float r = HandballSpec.GoalAreaDepth;
                Line(new Vector3(s * (HandballSpec.HalfLength - r), 0f, -goalHalf), new Vector3(s * (HandballSpec.HalfLength - r), 0f, goalHalf), HandballSpec.LineWidth);
                Arc(s, r, Mathf.PI * 0.5f, -Mathf.PI * 0.5f, 24, HandballSpec.LineWidth, false);

                // 9 m free-throw line: dashed, 15 cm segments with 15 cm gaps
                Line(new Vector3(s * (HandballSpec.HalfLength - HandballSpec.FreeThrowLineDepth), 0f, -goalHalf), new Vector3(s * (HandballSpec.HalfLength - HandballSpec.FreeThrowLineDepth), 0f, goalHalf), HandballSpec.LineWidth);
                Arc(s, HandballSpec.FreeThrowLineDepth, Mathf.PI * 0.5f, -Mathf.PI * 0.5f, 40, HandballSpec.LineWidth, true);

                // 7 m line and the 4 m goalkeeper restraining line
                float sevenX = s * (HandballSpec.HalfLength - HandballSpec.SevenMetreLineDepth);
                Line(new Vector3(sevenX, 0f, -0.5f), new Vector3(sevenX, 0f, 0.5f), HandballSpec.LineWidth);
                float gkX = s * (HandballSpec.HalfLength - HandballSpec.GoalkeeperLineDepth);
                Line(new Vector3(gkX, 0f, -0.075f), new Vector3(gkX, 0f, 0.075f), HandballSpec.LineWidth);

                // substitution lines, 15 cm each side of the centre line
                float subX = s * HandballSpec.SubstitutionLineOffset;
                Line(new Vector3(subX, 0f, -HandballSpec.HalfWidth), new Vector3(subX, 0f, -HandballSpec.HalfWidth + 0.8f), HandballSpec.LineWidth);
                Line(new Vector3(subX, 0f, HandballSpec.HalfWidth), new Vector3(subX, 0f, HandballSpec.HalfWidth - 0.8f), HandballSpec.LineWidth);
            }
        }

        private static void BuildGoal(int side)
        {
            var root = new GameObject("Goal" + (side < 0 ? "Home" : "Away")).transform;
            root.SetParent(Root, false);

            float x = side * HandballSpec.HalfLength;
            float goalHalf = HandballSpec.GoalWidth * 0.5f;
            float depth = HandballSpec.GoalDepth;
            float post = HandballSpec.PostSize;

            // posts and crossbar, 8 cm square section
            Box(root, new Vector3(x, HandballSpec.GoalHeight * 0.5f, -goalHalf), new Vector3(post, HandballSpec.GoalHeight, post), GoalMat);
            Box(root, new Vector3(x, HandballSpec.GoalHeight * 0.5f, goalHalf), new Vector3(post, HandballSpec.GoalHeight, post), GoalMat);
            Box(root, new Vector3(x, HandballSpec.GoalHeight, 0f), new Vector3(post, post, HandballSpec.GoalWidth + post), GoalMat);

            // net: back plane and two side planes, semi-transparent
            // the net is a lattice, not three solid white panels: at 0.02 m thick with a lit shader the old
            // panels read as big white boxes standing in the goal
            NetPanel(root, new Vector3(x + side * depth, HandballSpec.GoalHeight * 0.5f, 0f), HandballSpec.GoalWidth, HandballSpec.GoalHeight, true);
            NetPanel(root, new Vector3(x + side * depth * 0.5f, HandballSpec.GoalHeight * 0.5f, -goalHalf), depth, HandballSpec.GoalHeight, false);
            NetPanel(root, new Vector3(x + side * depth * 0.5f, HandballSpec.GoalHeight * 0.5f, goalHalf), depth, HandballSpec.GoalHeight, false);
            Box(root, new Vector3(x + side * depth * 0.5f, HandballSpec.GoalHeight, 0f), new Vector3(depth, 0.02f, HandballSpec.GoalWidth), NetMat);
        }


        /// <summary>Most of the stand sits, a fifth stands, the rest have their arms up.</summary>
        private static CrowdBuilder.Pose PoseFor(int hash)
        {
            int k = hash % 10;
            if (k < 7) return CrowdBuilder.Pose.Seated;
            if (k < 9) return CrowdBuilder.Pose.Standing;
            return CrowdBuilder.Pose.Cheering;
        }

        /// <summary>Stands, advertising boards and the roof: the hall the court sits in.</summary>
        private static void BuildArena()
        {
            var root = new GameObject("Arena").transform;
            root.SetParent(Root, false);

            Material seatDark = Mat(new Color(0.09f, 0.12f, 0.20f));
            Material seatLight = Mat(new Color(0.16f, 0.22f, 0.34f));
            Material concrete = Mat(new Color(0.22f, 0.23f, 0.25f));
            Material boardA = Mat(new Color(0.85f, 0.20f, 0.18f));
            Material boardB = Mat(new Color(0.95f, 0.95f, 0.95f));
            Material roofMat = Mat(new Color(0.34f, 0.36f, 0.40f));   // a lit hall ceiling, not a black slab

            float halfL = HandballSpec.HalfLength;
            float halfW = HandballSpec.HalfWidth;

            // stepped stands on the four sides
            const int tiers = 9;
            float tierDepth = 0.85f;
            float tierRise = 0.42f;

            for (int side = -1; side <= 1; side += 2)
            {
                for (int tier = 0; tier < tiers; tier++)
                {
                    float offset = 3.5f + tier * tierDepth;
                    float y = 0.3f + tier * tierRise;
                    float width = 2f + tier * 2f * tierDepth;

                    // long side stand
                    Box(root, new Vector3(0f, y, side * (halfW + offset)),
                        new Vector3(halfL * 2f + width, 0.35f, tierDepth), tier % 2 == 0 ? seatDark : seatLight, true);
                    // behind the goals
                    Box(root, new Vector3(side * (halfL + offset), y, 0f),
                        new Vector3(tierDepth, 0.35f, halfW * 2f + width), tier % 2 == 0 ? seatDark : seatLight, true);
                }
            }

            // The hall was open above the stands: the top row is at 3.7 m and the roof at 16.5 m, so a camera
            // above the stands looked out of the building and the empty background filled half the frame as a
            // flat grey slab. Four walls close the hall from the top row up to the roof, and they are solid so
            // the camera cast has something to pull against.
            {
                float wallTop = 16.4f, wallBottom = 3.2f;
                float wallY = (wallTop + wallBottom) * 0.5f;
                float wallH = wallTop - wallBottom;
                float standEdge = 3.5f + (tiers - 1) * tierDepth + tierDepth * 0.5f;   // outer face of the last row
                float longSpan = halfL * 2f + 26f;
                float endSpan = halfW * 2f + 26f;
                Material wallMat = Mat(new Color(0.21f, 0.24f, 0.30f));      // dark hall shell, lifted so it reads
                Material bandMat = Mat(new Color(0.30f, 0.33f, 0.38f));      // a lit band under the roof
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(root, new Vector3(0f, wallY, side * (halfW + standEdge)),
                        new Vector3(longSpan, wallH, 0.4f), wallMat, true);
                    Box(root, new Vector3(side * (halfL + standEdge), wallY, 0f),
                        new Vector3(0.4f, wallH, endSpan), wallMat, true);
                    // a lighter band at the top so the wall reads as a building, not a black void
                    Box(root, new Vector3(0f, wallTop - 1.2f, side * (halfW + standEdge - 0.3f)),
                        new Vector3(longSpan, 1.6f, 0.12f), bandMat);
                    Box(root, new Vector3(side * (halfL + standEdge - 0.3f), wallTop - 1.2f, 0f),
                        new Vector3(0.12f, 1.6f, endSpan), bandMat);
                }
            }

            // barrier walls between the court and the first row
            for (int side = -1; side <= 1; side += 2)
            {
                Box(root, new Vector3(0f, 0.5f, side * (halfW + 3.1f)), new Vector3(halfL * 2f + 8f, 1f, 0.3f), concrete, true);
                Box(root, new Vector3(side * (halfL + 3.1f), 0.5f, 0f), new Vector3(0.3f, 1f, halfW * 2f + 8f), concrete, true);
            }

            // advertising boards, alternating colours, just outside the safety zone
            int boards = 14;
            for (int i = 0; i < boards; i++)
            {
                float t = (i + 0.5f) / boards;
                float x = Mathf.Lerp(-halfL - 1.5f, halfL + 1.5f, t);
                Material mat = i % 2 == 0 ? boardA : boardB;
                Box(root, new Vector3(x, 0.55f, -(halfW + 1.6f)), new Vector3((halfL * 2f + 3f) / boards - 0.15f, 1.1f, 0.12f), mat);
                Box(root, new Vector3(x, 0.55f, halfW + 1.6f), new Vector3((halfL * 2f + 3f) / boards - 0.15f, 1.1f, 0.12f), mat);
            }
            for (int i = 0; i < 6; i++)
            {
                float t = (i + 0.5f) / 6f;
                float z = Mathf.Lerp(-halfW - 1.5f, halfW + 1.5f, t);
                Material mat = i % 2 == 0 ? boardB : boardA;
                Box(root, new Vector3(-(halfL + 1.6f), 0.55f, z), new Vector3(0.12f, 1.1f, (halfW * 2f + 3f) / 6f - 0.15f), mat);
                Box(root, new Vector3(halfL + 1.6f, 0.55f, z), new Vector3(0.12f, 1.1f, (halfW * 2f + 3f) / 6f - 0.15f), mat);
            }

            // ---- the ceiling: trusses across the hall, floodlights that light the court, sponsor panels
            // A single grey slab over the whole arena was the last thing that read as "not finished". These
            // sit under the roof at 16.5 m and above every camera the director can cut to.
            {
                Material trussMat = Mat(new Color(0.26f, 0.28f, 0.31f));
                Material lampMat = Mat(new Color(1f, 0.97f, 0.86f));
                // a bright material under a roof reads as grey plastic: emission is what makes a lamp look
                // lit on a web build with no post processing
                lampMat.EnableKeyword("_EMISSION");
                lampMat.SetColor("_EmissionColor", new Color(2.4f, 2.26f, 1.87f));
                Material panelA = Mat(new Color(0.10f, 0.35f, 0.75f));
                Material panelB = Mat(new Color(0.85f, 0.20f, 0.18f));
                Material panelC = Mat(new Color(0.95f, 0.95f, 0.95f));

                // four trusses running the length of the hall, with diagonal bracing between the chords
                for (int k = -2; k <= 2; k++)
                {
                    if (k == 0) continue;
                    float z = k * (halfW * 0.5f);
                    Box(root, new Vector3(0f, 15.2f, z), new Vector3(halfL * 2f + 12f, 0.22f, 0.22f), trussMat);
                    Box(root, new Vector3(0f, 14.4f, z), new Vector3(halfL * 2f + 12f, 0.16f, 0.16f), trussMat);
                    for (int d = -8; d <= 8; d++)
                        Box(root, new Vector3(d * 2.6f, 14.8f, z), new Vector3(0.10f, 1.0f, 0.10f), trussMat);
                }
                // cross members, so the ceiling reads as a structure and not as stripes
                for (int k = -6; k <= 6; k++)
                    Box(root, new Vector3(k * 3.2f, 15.2f, 0f), new Vector3(0.16f, 0.16f, halfW * 2f + 8f), trussMat);

                // floodlight clusters: four banks of lamps, each pointing at the court
                for (int i = -1; i <= 1; i += 2)
                {
                    for (int j = -1; j <= 1; j += 2)
                    {
                        float x = i * halfL * 0.55f, z = j * halfW * 0.55f;
                        Box(root, new Vector3(x, 14.9f, z), new Vector3(3.4f, 0.30f, 1.5f), trussMat);
                        for (int l = 0; l < 4; l++)
                            Box(root, new Vector3(x - 1.2f + l * 0.8f, 14.68f, z),
                                new Vector3(0.62f, 0.16f, 1.2f), lampMat);
                    }
                }

                // sponsor panels hung between the trusses, alternating colours so the roof has rhythm
                Material[] panels = { panelA, panelB, panelC };
                for (int k = -5; k <= 5; k++)
                {
                    Material pm = panels[(k + 5) % 3];
                    Box(root, new Vector3(k * 3.4f, 14.55f, -(halfW * 0.52f)),
                        new Vector3(2.6f, 0.9f, 0.08f), pm);
                    Box(root, new Vector3(k * 3.4f, 14.55f, halfW * 0.52f),
                        new Vector3(2.6f, 0.9f, 0.08f), pm);
                }
            }

            // roof and light panels
            // the roof sits high enough to stay out of the player camera's frame; at 12.5 m it filled the top
            // half of the screen with a black slab
            Box(root, new Vector3(0f, 16.5f, 0f), new Vector3(halfL * 2f + 26f, 0.5f, halfW * 2f + 26f), roofMat, true);
            Material lightMat = Mat(new Color(1f, 0.98f, 0.9f));
            for (int i = -1; i <= 1; i += 2)
            {
                Box(root, new Vector3(0f, 16.1f, i * 6f), new Vector3(halfL * 1.4f, 0.15f, 0.8f), lightMat);
                Box(root, new Vector3(i * halfL * 0.55f, 12.1f, 0f), new Vector3(0.8f, 0.15f, halfW * 1.4f), lightMat);
            }
        }



        /// <summary>
        /// The detail that makes the hall read as a real arena on camera: ventilation, the lighting truss,
        /// shot clocks, a seated crowd and the television camera platforms.
        /// </summary>
        private static void BuildArenaDetail()
        {
            var root = new GameObject("ArenaDetail").transform;
            root.SetParent(Root, false);

            float halfL = HandballSpec.HalfLength;
            float halfW = HandballSpec.HalfWidth;

            Material metal = Mat(new Color(0.42f, 0.44f, 0.47f));
            Material duct = Mat(new Color(0.55f, 0.56f, 0.58f));
            Material grille = Mat(new Color(0.30f, 0.31f, 0.33f));
            Material lamp = Mat(new Color(0.98f, 0.88f, 0.62f));
            Material housing = Mat(new Color(0.08f, 0.09f, 0.10f));
            Material clockBody = Mat(new Color(0.06f, 0.06f, 0.07f));
            Material clockFace = Mat(new Color(0.90f, 0.25f, 0.10f));

            // ---- ventilation: supply ducts under the roof with grilles, plus end-wall extractors
            for (int i = -1; i <= 1; i += 2)
            {
                float z = i * (halfW + 2.4f);
                // solid: a grey box the camera can put its lens against must be visible to the cast, and the
                // extractors on the end walls were the slab F1 kept naming at 1.7 m
                Box(root, new Vector3(0f, 10.9f, z), new Vector3(halfL * 1.9f, 0.55f, 0.55f), duct, true);
                for (int k = -6; k <= 6; k++)
                    Box(root, new Vector3(k * 2.6f, 10.6f, z), new Vector3(0.9f, 0.08f, 0.5f), grille);
            }
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * (halfL + 4.2f);
                // the extractor sits on the end wall at eye height for the crane: solid, and the camera clamp
                // below keeps the lens off it
                Box(root, new Vector3(x, 8.4f, 0f), new Vector3(0.4f, 1.6f, 3.2f), duct, true);
                for (int k = -2; k <= 2; k++)
                    Box(root, new Vector3(x, 8.4f + k * 0.32f, 0f), new Vector3(0.12f, 0.10f, 2.8f), grille);
            }

            // ---- lighting truss: a steel grid with lamp banks aimed at the floor
            for (int i = -1; i <= 1; i += 2)
            {
                float z = i * 5.5f;
                Box(root, new Vector3(0f, 15.9f, z), new Vector3(halfL * 2f + 6f, 0.18f, 0.18f), metal);
                for (int k = -3; k <= 3; k++)
                {
                    // a dark housing with a warm face inside it: a bare white slab at this height read as a
                    // floating white box with no material
                    Box(root, new Vector3(k * 6.5f, 15.80f, z), new Vector3(1.7f, 0.30f, 0.62f), metal);
                    Box(root, new Vector3(k * 6.5f, 15.64f, z), new Vector3(1.45f, 0.10f, 0.44f), lamp);
                }
            }
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * (halfL - 2f);
                Box(root, new Vector3(x, 15.9f, 0f), new Vector3(0.18f, 0.18f, halfW * 2f + 4f), metal);
            }

            // ---- shot clocks on a post behind each goal, facing the court
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * (halfL + 2.2f);
                Box(root, new Vector3(x, 1.5f, halfW * 0.55f), new Vector3(0.14f, 3f, 0.14f), metal);
                Box(root, new Vector3(x, 3.1f, halfW * 0.55f), new Vector3(0.35f, 0.75f, 0.75f), clockBody);
                Box(root, new Vector3(x - i * 0.19f, 3.1f, halfW * 0.55f), new Vector3(0.03f, 0.55f, 0.55f), clockFace);
            }

            // ---- a seated crowd: rows of bodies in the stands, colours hashed so the rows read as people
            Color[] crowdColours =
            {
                new Color(0.16f, 0.20f, 0.32f), new Color(0.35f, 0.12f, 0.14f), new Color(0.55f, 0.55f, 0.58f),
                new Color(0.20f, 0.30f, 0.22f), new Color(0.62f, 0.52f, 0.18f), new Color(0.10f, 0.10f, 0.12f),
                new Color(0.72f, 0.70f, 0.66f)
            };
            Material[] crowdMats = new Material[crowdColours.Length];
            for (int c = 0; c < crowdColours.Length; c++) crowdMats[c] = Mat(crowdColours[c]);

            const int tiers = 9;
            const float tierDepth = 0.85f, tierRise = 0.42f;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int tier = 0; tier < tiers; tier++)
                {
                    float offset = 3.5f + tier * tierDepth;
                    float y = 0.3f + tier * tierRise + 0.30f;
                    float width = 2f + tier * 2f * tierDepth;

                    // people, not cubes: each seat gets a torso, a head, legs and arms, and one of three
                    // poses so the stand has some life in it
                    int seats = Application.isMobilePlatform ? 14 : 22;
                    for (int s = 0; s < seats; s++)
                    {
                        if ((s * 7 + tier * 3 + side) % 11 == 0) continue;   // empty seats
                        float x = Mathf.Lerp(-(halfL + width * 0.5f), halfL + width * 0.5f, (s + 0.5f) / seats);
                        int hash = (s * 31 + tier * 17 + (side + 2) * 7) & 0x7fffffff;
                        Material m = crowdMats[hash % crowdMats.Length];
                        CrowdBuilder.Pose pose = PoseFor(hash);
                        float jitter = 0.02f * (((hash >> 5) % 5) - 2);
                        Crowd.Add(CrowdBuilder.Place(root,
                            new Vector3(x + jitter, y - 0.30f, side * (halfW + offset)),
                            side > 0 ? 180f : 0f, pose, m));
                    }

                    // behind the goals
                    int endSeats = Application.isMobilePlatform ? 6 : 9;
                    for (int s = 0; s < endSeats; s++)
                    {
                        if ((s * 5 + tier) % 9 == 0) continue;
                        float z = Mathf.Lerp(-(halfW + width * 0.5f), halfW + width * 0.5f, (s + 0.5f) / endSeats);
                        int hash = (s * 23 + tier * 13 + (side + 2) * 5) & 0x7fffffff;
                        Material m = crowdMats[hash % crowdMats.Length];
                        CrowdBuilder.Pose pose = PoseFor(hash);
                        Crowd.Add(CrowdBuilder.Place(root,
                            new Vector3(side * (halfL + offset), y - 0.30f, z),
                            side > 0 ? 90f : -90f, pose, m));
                    }
                }
            }

            // ---- aisles through the stands, exit tunnels at the corners, banners and the media row
            Material stairMat = Mat(new Color(0.16f, 0.17f, 0.20f));
            Material tunnelMat = Mat(new Color(0.03f, 0.03f, 0.04f));
            Material bannerA = Mat(new Color(0.12f, 0.30f, 0.62f));
            Material bannerB = Mat(new Color(0.72f, 0.16f, 0.16f));
            Material deskMat = Mat(new Color(0.18f, 0.19f, 0.22f));

            for (int side = -1; side <= 1; side += 2)
            {
                // aisles every 8 m along the long stands
                for (int k = -2; k <= 2; k++)
                {
                    float x = k * 8f;
                    for (int tier = 0; tier < 9; tier++)
                    {
                        float offset = 3.5f + tier * 0.85f;
                        float y = 0.3f + tier * 0.42f;
                        Box(root, new Vector3(x, y + 0.18f, side * (halfW + offset)),
                            new Vector3(1.1f, 0.36f, 0.85f), stairMat);
                    }
                }

                // exit tunnels behind each goal end
                for (int k = -1; k <= 1; k += 2)
                {
                    Box(root, new Vector3(side * (halfL + 12.5f), 1.4f, k * 6.5f),
                        new Vector3(2.4f, 2.8f, 3.2f), tunnelMat);
                }
            }

            // banners hanging under the roof
            for (int k = -3; k <= 3; k++)
            {
                if (k == 0) continue;
                Material b = (k % 2 == 0) ? bannerA : bannerB;
                // hung from the truss, not floating in mid air where they were left when the roof went up
                Box(root, new Vector3(k * 5.5f, 14.6f, -(halfW + 9.5f)), new Vector3(2.2f, 3.4f, 0.08f), b);
                Box(root, new Vector3(k * 5.5f, 14.6f, halfW + 9.5f), new Vector3(2.2f, 3.4f, 0.08f), b);
            }

            // the media row: a long desk with seats on the far touchline
            for (int k = -6; k <= 6; k++)
            {
                Box(root, new Vector3(k * 2.4f, 0.95f, halfW + 5.4f), new Vector3(2.2f, 0.10f, 0.7f), deskMat);
                Box(root, new Vector3(k * 2.4f, 0.55f, halfW + 5.9f), new Vector3(0.55f, 0.85f, 0.45f), deskMat);
            }

            // ball kids at the four corners, standing by the barrier
            Material kidKit = Mat(new Color(0.93f, 0.72f, 0.12f));
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float kx = sx * (halfL + 2.6f), kz = sz * (halfW + 2.4f);
                    Box(root, new Vector3(kx, 0.75f, kz), new Vector3(0.34f, 0.80f, 0.26f), kidKit);
                    Box(root, new Vector3(kx, 1.30f, kz), new Vector3(0.20f, 0.22f, 0.20f), Mat(new Color(0.72f, 0.55f, 0.42f)));
                }
            }

            // ---- television camera platforms, one per broadcast position
            BuildTvCamera(root, new Vector3(0f, 6.4f, -(halfW + 8.5f)), new Vector3(0f, -1f, 1f), metal, housing);
            BuildTvCamera(root, new Vector3(-(halfL + 7.5f), 7.2f, -(halfW + 6f)), new Vector3(1f, -1f, 1f), metal, housing);
            BuildTvCamera(root, new Vector3(halfL + 7.5f, 7.2f, -(halfW + 6f)), new Vector3(-1f, -1f, 1f), metal, housing);
            BuildTvCamera(root, new Vector3(0f, 3.2f, halfW + 3.4f), new Vector3(0f, -0.35f, -1f), metal, housing);
        }

        private static void BuildTvCamera(Transform parent, Vector3 pos, Vector3 aim, Material metal, Material body)
        {
            Box(parent, pos + new Vector3(0f, -0.25f, 0f), new Vector3(1.1f, 0.12f, 0.8f), metal);
            // a column down to the top of the stands: the old 1.3 m stub left the platform hanging in mid air
            // on the wall, which is what read as a floating grey rectangle
            float standTop = 3.4f;
            float column = Mathf.Max(0.8f, pos.y - standTop);
            Box(parent, new Vector3(pos.x, standTop + column * 0.5f, pos.z), new Vector3(0.18f, column, 0.18f), metal);
            Vector3 dir = aim.normalized;
            Box(parent, pos + dir * 0.35f, new Vector3(0.34f, 0.30f, 0.62f), body);
            Box(parent, pos + dir * 0.78f, new Vector3(0.22f, 0.22f, 0.22f), metal);
        }

        /// <summary>The substitution area: bench, seats, the coach and the match delegate's table.</summary>
        private static void BuildBench()
        {
            var root = new GameObject("Bench").transform;
            root.SetParent(Root, false);

            Material benchMat = Mat(new Color(0.12f, 0.30f, 0.55f));
            Material tableMat = Mat(new Color(0.16f, 0.16f, 0.18f));
            Material skin = Mat(new Color(0.66f, 0.50f, 0.38f));
            Material kitA = Mat(new Color(0.10f, 0.35f, 0.75f));
            Material kitB = Mat(new Color(0.80f, 0.15f, 0.15f));
            Material suit = Mat(new Color(0.14f, 0.14f, 0.16f));

            float halfL = HandballSpec.HalfLength;
            float halfW = HandballSpec.HalfWidth;

            // bench rows on both halves of the substitution side
            for (int side = -1; side <= 1; side += 2)
            {
                float z = -(halfW + 2.4f);
                Box(root, new Vector3(side * 6f, 0.45f, z), new Vector3(9f, 0.12f, 0.55f), benchMat);
                Box(root, new Vector3(side * 6f, 0.85f, z - 0.35f), new Vector3(9f, 0.55f, 0.10f), benchMat);

                // substitutes sitting on the bench
                for (int i = 0; i < 6; i++)
                {
                    float x = side * 6f - 3.4f + i * 1.35f;
                    Material kit = side < 0 ? kitA : kitB;
                    Box(root, new Vector3(x, 0.85f, z), new Vector3(0.42f, 0.55f, 0.30f), kit);
                    Box(root, new Vector3(x, 1.24f, z + 0.02f), new Vector3(0.20f, 0.22f, 0.20f), skin);
                }

                // the coach standing at the edge of his area
                float coachX = side * (HandballSpec.SubstitutionAreaHalfWidth + 0.6f);
                Box(root, new Vector3(coachX, 1.15f, z), new Vector3(0.42f, 0.75f, 0.28f), suit);
                Box(root, new Vector3(coachX, 1.68f, z), new Vector3(0.20f, 0.23f, 0.20f), skin);

                // the delegate's table at the centre line
                Box(root, new Vector3(side * 1.2f, 0.72f, z - 0.9f), new Vector3(1.6f, 0.08f, 0.7f), tableMat);
                Box(root, new Vector3(side * 1.2f, 0.36f, z - 0.9f), new Vector3(0.08f, 0.72f, 0.08f), tableMat);
            }

            // the scoreboard: a dark panel with the two team colours, high above the centre line
            Material panel = Mat(new Color(0.09f, 0.10f, 0.12f));
            Material bezel = Mat(new Color(0.42f, 0.44f, 0.48f));
            Box(root, new Vector3(0f, 7.2f, -(halfW + 12.1f)), new Vector3(9.6f, 3.7f, 0.18f), bezel);
            Box(root, new Vector3(0f, 7.2f, -(halfW + 12f)), new Vector3(9f, 3.2f, 0.25f), panel);
            Box(root, new Vector3(-2.4f, 7.2f, -(halfW + 11.85f)), new Vector3(3.6f, 2.6f, 0.06f), kitA);
            Box(root, new Vector3(2.4f, 7.2f, -(halfW + 11.85f)), new Vector3(3.6f, 2.6f, 0.06f), kitB);
        }

        /// <summary>A goal net: a grid of thin bars instead of a solid panel.</summary>
        private static void NetPanel(Transform parent, Vector3 centre, float width, float height, bool facingX)
        {
            Material cord = Mat(new Color(0.55f, 0.57f, 0.60f));
            const int cols = 9, rows = 7;
            for (int i = 0; i <= cols; i++)
            {
                float t = (float)i / cols - 0.5f;
                Vector3 p = facingX ? centre + new Vector3(0f, 0f, t * width) : centre + new Vector3(t * width, 0f, 0f);
                Box(parent, p, new Vector3(0.03f, height, 0.03f), cord);
            }
            for (int j = 0; j <= rows; j++)
            {
                float t = (float)j / rows - 0.5f;
                Vector3 p = centre + new Vector3(0f, t * height, 0f);
                Vector3 size = facingX ? new Vector3(0.03f, 0.03f, width) : new Vector3(width, 0.03f, 0.03f);
                Box(parent, p, size, cord);
            }
        }

        private static Transform Box(Transform parent, Vector3 pos, Vector3 size, Material mat, bool solid = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            // only the big surfaces keep a collider: the camera casts against them to pull itself out of the
            // stands and the roof. A collider on every seat would be thousands of them for no gain.
            if (!solid) Object.Destroy(go.GetComponent<Collider>());
            return go.transform;
        }

        private static void Line(Vector3 a, Vector3 b, float width)
        {
            Vector3 mid = (a + b) * 0.5f;
            Vector3 dir = b - a;
            float len = dir.magnitude;
            if (len < 1e-4f) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Line";
            go.transform.SetParent(Root, false);
            go.transform.position = new Vector3(mid.x, LineY, mid.z);
            go.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            go.transform.localScale = new Vector3(width, 0.006f, len);
            go.GetComponent<Renderer>().sharedMaterial = LineMat;
            Object.Destroy(go.GetComponent<Collider>());
        }

        private static void Arc(int side, float radius, float fromAng, float toAng, int steps, float width, bool dashed)
        {
            Vector3 prev = ArcPoint(side, radius, fromAng);
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float ang = Mathf.Lerp(fromAng, toAng, t);
                Vector3 p = ArcPoint(side, radius, ang);
                if (!dashed || i % 2 == 0) Line(prev, p, width);
                prev = p;
            }
        }

        private static Vector3 ArcPoint(int side, float radius, float ang)
        {
            float x = side * (HandballSpec.HalfLength - radius * Mathf.Cos(ang));
            float z = radius * Mathf.Sin(ang);
            return new Vector3(x, 0f, z);
        }

        private static void Circle(Vector3 centre, float radius, int steps, float width)
        {
            Vector3 prev = centre + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float ang = i / (float)steps * Mathf.PI * 2f;
                Vector3 p = centre + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                Line(prev, p, width);
                prev = p;
            }
        }
    }
}
