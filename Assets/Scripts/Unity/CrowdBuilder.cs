using System.Collections.Generic;
using UnityEngine;

namespace Handball.Unity
{
    /// <summary>
    /// The crowd, as people rather than coloured boxes.
    ///
    /// Each spectator is one GameObject that shares one of three small meshes (seated, standing, arms up)
    /// and one of seven shared materials, so the whole stand is a few hundred tiny meshes that Unity can
    /// batch, not a few thousand separate boxes. Every figure is a torso, a head, two legs and two arms;
    /// at stand distance that reads as a person, which the old row of cubes never did.
    /// </summary>
    public static class CrowdBuilder
    {
        public enum Pose { Seated, Standing, Cheering }

        private static readonly Dictionary<Pose, Mesh> _meshes = new Dictionary<Pose, Mesh>();

        public static Mesh MeshFor(Pose pose)
        {
            Mesh m;
            if (_meshes.TryGetValue(pose, out m) && m != null) return m;
            m = Build(pose);
            _meshes[pose] = m;
            return m;
        }

        private static Mesh Build(Pose pose)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();

            float hipY = pose == Pose.Seated ? 0.34f : 0.72f;
            float torsoH = pose == Pose.Seated ? 0.44f : 0.58f;

            // torso
            Box(verts, tris, new Vector3(0f, hipY + torsoH * 0.5f, 0f), new Vector3(0.34f, torsoH, 0.22f));
            // head
            Sphere(verts, tris, new Vector3(0f, hipY + torsoH + 0.13f, 0f), 0.105f);

            // legs: folded in front when seated, straight down when standing
            if (pose == Pose.Seated)
            {
                Box(verts, tris, new Vector3(0f, hipY - 0.10f, 0.16f), new Vector3(0.30f, 0.16f, 0.34f));
            }
            else
            {
                Box(verts, tris, new Vector3(-0.09f, hipY * 0.5f, 0f), new Vector3(0.13f, hipY, 0.16f));
                Box(verts, tris, new Vector3(0.09f, hipY * 0.5f, 0f), new Vector3(0.13f, hipY, 0.16f));
            }

            // arms: hanging, or up for a cheer
            if (pose == Pose.Cheering)
            {
                Arm(verts, tris, -0.20f, hipY + torsoH * 0.92f, -55f);
                Arm(verts, tris, 0.20f, hipY + torsoH * 0.92f, 55f);
            }
            else
            {
                Arm(verts, tris, -0.20f, hipY + torsoH * 0.92f, -8f);
                Arm(verts, tris, 0.20f, hipY + torsoH * 0.92f, 8f);
            }

            var mesh = new Mesh();
            mesh.name = "Crowd" + pose;
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>One arm, tilted out from the shoulder by <paramref name="angle"/> degrees.</summary>
        private static void Arm(List<Vector3> verts, List<int> tris, float x, float y, float angle)
        {
            const float length = 0.40f;
            float rad = angle * Mathf.Deg2Rad;
            Vector3 shoulder = new Vector3(x, y, 0f);
            Vector3 dir = new Vector3(Mathf.Sin(rad), -Mathf.Cos(rad), 0f);
            Vector3 centre = shoulder + dir * (length * 0.5f);
            BoxRotated(verts, tris, centre, new Vector3(0.09f, length, 0.09f), angle);
        }

        private static void Box(List<Vector3> verts, List<int> tris, Vector3 centre, Vector3 size)
        {
            BoxRotated(verts, tris, centre, size, 0f);
        }

        private static void BoxRotated(List<Vector3> verts, List<int> tris, Vector3 centre, Vector3 size, float angleDeg)
        {
            int start = verts.Count;
            Quaternion q = Quaternion.Euler(0f, 0f, angleDeg);
            Vector3 h = size * 0.5f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = new Vector3(
                    (i & 1) == 0 ? -h.x : h.x,
                    (i & 2) == 0 ? -h.y : h.y,
                    (i & 4) == 0 ? -h.z : h.z);
                verts.Add(centre + q * p);
            }
            int[] faces =
            {
                0,2,1, 1,2,3,  4,5,6, 5,7,6,
                0,1,4, 1,5,4,  2,6,3, 3,6,7,
                0,4,2, 2,4,6,  1,3,5, 3,7,5
            };
            for (int i = 0; i < faces.Length; i++) tris.Add(start + faces[i]);
        }

        private static void Sphere(List<Vector3> verts, List<int> tris, Vector3 centre, float radius)
        {
            const int seg = 8, ring = 5;
            int start = verts.Count;
            for (int r = 0; r <= ring; r++)
            {
                float phi = Mathf.PI * r / ring;
                for (int s = 0; s <= seg; s++)
                {
                    float theta = 2f * Mathf.PI * s / seg;
                    verts.Add(centre + new Vector3(
                        Mathf.Sin(phi) * Mathf.Cos(theta),
                        Mathf.Cos(phi),
                        Mathf.Sin(phi) * Mathf.Sin(theta)) * radius);
                }
            }
            for (int r = 0; r < ring; r++)
            {
                for (int s = 0; s < seg; s++)
                {
                    int a = start + r * (seg + 1) + s;
                    int b = a + seg + 1;
                    tris.Add(a); tris.Add(b); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
                }
            }
        }

        /// <summary>Places one spectator and hands the transform back for the celebration bob.</summary>
        public static Transform Place(Transform parent, Vector3 position, float yaw, Pose pose, Material material)
        {
            var go = new GameObject("Fan");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = MeshFor(pose);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
    }
}
