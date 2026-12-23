using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Handball.Core.Assets;
using UnityEngine;
using UnityEngine.Networking;

namespace Handball.Unity
{
    /// <summary>
    /// Turns a parsed glTF model into a Unity object: node hierarchy, skinned meshes, textures and
    /// materials. Everything is built at runtime from bytes, so the game ships the same .glb files on
    /// every platform (StreamingAssets) and needs no import step and no extra package.
    /// </summary>
    public static class PlayerModelBuilder
    {
        public static GameObject Build(GlbModel model, string name, Shader shader)
        {
            var root = new GameObject(name);
            var transforms = new Transform[model.Nodes.Count];

            // every node becomes a transform first, so parenting is order independent
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                var go = new GameObject(model.Nodes[i].Name.Length > 0 ? model.Nodes[i].Name : "node" + i);
                transforms[i] = go.transform;
                transforms[i].SetParent(root.transform, false);
            }
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                GlbNode n = model.Nodes[i];
                transforms[i].localPosition = new Vector3(n.Translation[0], n.Translation[1], n.Translation[2]);
                transforms[i].localRotation = new Quaternion(n.Rotation[0], n.Rotation[1], n.Rotation[2], n.Rotation[3]);
                transforms[i].localScale = new Vector3(n.Scale[0], n.Scale[1], n.Scale[2]);
                foreach (int child in n.Children)
                    if (child >= 0 && child < transforms.Length)
                        transforms[child].SetParent(transforms[i], false);
            }

            // textures and materials, one material per glTF material
            var materials = new Material[model.Materials.Count];
            for (int i = 0; i < model.Materials.Count; i++)
            {
                GlbMaterial gm = model.Materials[i];
                var mat = new Material(shader);
                mat.name = gm.Name.Length > 0 ? gm.Name : "material" + i;
                var color = new Color(gm.BaseColor[0], gm.BaseColor[1], gm.BaseColor[2], gm.BaseColor[3]);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                mat.color = color;
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 1f - Mathf.Clamp01(gm.Roughness));
                if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 1f - Mathf.Clamp01(gm.Roughness));
                if (gm.BaseColorTexture >= 0 && gm.BaseColorTexture < model.Textures.Count)
                {
                    int src = model.Textures[gm.BaseColorTexture].Source;
                    if (src >= 0 && src < model.Images.Count && model.Images[src].Data != null)
                    {
                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                        if (tex.LoadImage(model.Images[src].Data))
                        {
                            tex.name = mat.name + "_albedo";
                            tex.wrapMode = TextureWrapMode.Clamp;
                            tex.filterMode = FilterMode.Bilinear;
                            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                            mat.mainTexture = tex;
                        }
                    }
                }
                materials[i] = mat;
            }

            // skinned meshes: bones come from the skin, bind poses from the inverse bind matrices
            Transform[] bones = null;
            Matrix4x4[] bindPoses = null;
            if (model.Skin != null && model.Skin.Joints.Length > 0)
            {
                bones = new Transform[model.Skin.Joints.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    int node = model.Skin.Joints[i];
                    bones[i] = node >= 0 && node < transforms.Length ? transforms[node] : null;
                }
                int ibmCount = model.Skin.InverseBind.Length / 16;
                bindPoses = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    if (i < ibmCount)
                    {
                        // glTF matrices are column major, which is also how Unity's indexer is laid out
                        int o = i * 16;
                        var m = new Matrix4x4();
                        for (int c = 0; c < 4; c++)
                            for (int r = 0; r < 4; r++)
                                m[r, c] = model.Skin.InverseBind[o + c * 4 + r];
                        bindPoses[i] = m;
                    }
                    else bindPoses[i] = Matrix4x4.identity;
                }
            }

            for (int i = 0; i < model.Nodes.Count; i++)
            {
                GlbNode n = model.Nodes[i];
                for (int p = n.PrimitiveStart; p < n.PrimitiveStart + n.PrimitiveCount; p++)
                {
                    GlbPrimitive gp = model.Primitives[p];
                    Mesh mesh = BuildMesh(gp, name + "_" + i + "_" + p);
                    var go = new GameObject("mesh" + p);
                    go.transform.SetParent(transforms[i], false);
                    var mr = go.AddComponent<MeshRenderer>();
                    Material mat = gp.Material >= 0 && gp.Material < materials.Length ? materials[gp.Material] : null;
                    if (mat == null) mat = new Material(shader);
                    mr.sharedMaterial = mat;
                    if (bones != null && gp.Joints != null)
                    {
                        var smr = go.AddComponent<SkinnedMeshRenderer>();
                        smr.sharedMesh = mesh;
                        smr.bones = bones;
                        smr.rootBone = bones[0];
                        smr.sharedMaterials = new[] { mat };
                        smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                        smr.receiveShadows = true;
                        if (bindPoses != null) mesh.bindposes = bindPoses;
                        UnityEngine.Object.Destroy(mr);
                    }
                    else
                    {
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    }
                }
            }
            return root;
        }

        private static Mesh BuildMesh(GlbPrimitive gp, string name)
        {
            int verts = gp.VertexCount;
            var mesh = new Mesh { name = name };
            if (verts > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var positions = new Vector3[verts];
            for (int i = 0; i < verts; i++)
                positions[i] = new Vector3(gp.Positions[i * 3], gp.Positions[i * 3 + 1], gp.Positions[i * 3 + 2]);
            mesh.vertices = positions;

            if (gp.Normals != null && gp.Normals.Length >= verts * 3)
            {
                var normals = new Vector3[verts];
                for (int i = 0; i < verts; i++)
                    normals[i] = new Vector3(gp.Normals[i * 3], gp.Normals[i * 3 + 1], gp.Normals[i * 3 + 2]);
                mesh.normals = normals;
            }
            if (gp.Uvs != null && gp.Uvs.Length >= verts * 2)
            {
                var uvs = new Vector2[verts];
                for (int i = 0; i < verts; i++)
                    uvs[i] = new Vector2(gp.Uvs[i * 2], gp.Uvs[i * 2 + 1]);
                mesh.uv = uvs;
            }
            if (gp.Joints != null && gp.Weights != null)
            {
                var boneWeights = new BoneWeight[verts];
                for (int i = 0; i < verts; i++)
                {
                    boneWeights[i].boneIndex0 = gp.Joints[i * 4];
                    boneWeights[i].boneIndex1 = gp.Joints[i * 4 + 1];
                    boneWeights[i].boneIndex2 = gp.Joints[i * 4 + 2];
                    boneWeights[i].boneIndex3 = gp.Joints[i * 4 + 3];
                    boneWeights[i].weight0 = gp.Weights[i * 4];
                    boneWeights[i].weight1 = gp.Weights[i * 4 + 1];
                    boneWeights[i].weight2 = gp.Weights[i * 4 + 2];
                    boneWeights[i].weight3 = gp.Weights[i * 4 + 3];
                }
                mesh.boneWeights = boneWeights;
            }
            // glTF front faces are counter clockwise, Unity wants clockwise: flip the winding
            var tris = new int[gp.Indices.Length];
            for (int i = 0; i + 2 < gp.Indices.Length; i += 3)
            {
                tris[i] = gp.Indices[i];
                tris[i + 1] = gp.Indices[i + 2];
                tris[i + 2] = gp.Indices[i + 1];
            }
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>Loads the player .glb files that ship in StreamingAssets.</summary>
    public sealed class PlayerModelLibrary
    {
        public readonly Dictionary<string, GameObject> Templates = new Dictionary<string, GameObject>();
        public bool Loaded;
        public string Error;

        public IEnumerator LoadAll(MonoBehaviour host, string[] files, Shader shader)
        {
            foreach (string file in files)
            {
                string path = Path.Combine(Path.Combine(Application.streamingAssetsPath, "Players"), file);
                using (var req = UnityWebRequest.Get(path))
                {
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Error = file + ": " + req.error;
                        Debug.LogWarning("model load failed " + Error);
                        continue;
                    }
                    GlbModel model;
                    try
                    {
                        model = GlbLoader.Load(req.downloadHandler.data);
                    }
                    catch (Exception e)
                    {
                        Error = file + ": " + e.Message;
                        Debug.LogWarning("model parse failed " + Error);
                        continue;
                    }
                    GameObject go = PlayerModelBuilder.Build(model, file, shader);
                    go.SetActive(false);
                    Templates[file] = go;
                }
            }
            Loaded = Templates.Count > 0;
        }
    }
}
