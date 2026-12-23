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
        }

        private static Material Mat(Color c, float alpha = 1f)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Diffuse");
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
            Box(root, new Vector3(x + side * depth, HandballSpec.GoalHeight * 0.5f, 0f), new Vector3(0.02f, HandballSpec.GoalHeight, HandballSpec.GoalWidth), NetMat);
            Box(root, new Vector3(x + side * depth * 0.5f, HandballSpec.GoalHeight * 0.5f, -goalHalf), new Vector3(depth, HandballSpec.GoalHeight, 0.02f), NetMat);
            Box(root, new Vector3(x + side * depth * 0.5f, HandballSpec.GoalHeight * 0.5f, goalHalf), new Vector3(depth, HandballSpec.GoalHeight, 0.02f), NetMat);
            Box(root, new Vector3(x + side * depth * 0.5f, HandballSpec.GoalHeight, 0f), new Vector3(depth, 0.02f, HandballSpec.GoalWidth), NetMat);
        }

        private static void Box(Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(go.GetComponent<Collider>());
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
