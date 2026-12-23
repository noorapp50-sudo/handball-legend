using System;
using System.Collections.Generic;

namespace Handball.Core.Assets
{
    /// <summary>One drawable piece of a mesh, already unpacked into plain arrays.</summary>
    public sealed class GlbPrimitive
    {
        public float[] Positions;   // xyz per vertex
        public float[] Normals;     // xyz per vertex
        public float[] Uvs;         // uv per vertex
        public int[] Joints;        // 4 bone indices per vertex
        public float[] Weights;     // 4 weights per vertex
        public int[] Indices;
        public int Material;
        public int VertexCount => Positions != null ? Positions.Length / 3 : 0;
    }

    public sealed class GlbNode
    {
        public string Name = "";
        public int[] Children = new int[0];
        public float[] Translation = { 0f, 0f, 0f };
        public float[] Rotation = { 0f, 0f, 0f, 1f };  // xyzw
        public float[] Scale = { 1f, 1f, 1f };
        public int Mesh = -1;
        public int Skin = -1;
        public int PrimitiveStart;
        public int PrimitiveCount;
    }

    public sealed class GlbMaterial
    {
        public string Name = "";
        public float[] BaseColor = { 1f, 1f, 1f, 1f };
        public int BaseColorTexture = -1;
        public float Metallic = 1f;
        public float Roughness = 1f;
        public bool DoubleSided;
    }

    public sealed class GlbTexture { public int Source = -1; }

    public sealed class GlbImage
    {
        public string MimeType = "";
        public byte[] Data;
    }

    public sealed class GlbSkin
    {
        public int[] Joints = new int[0];
        public float[] InverseBind = new float[0];   // 16 floats per joint
        public int Skeleton = -1;
    }

    public sealed class GlbModel
    {
        public readonly List<GlbNode> Nodes = new List<GlbNode>();
        public readonly List<GlbPrimitive> Primitives = new List<GlbPrimitive>();
        public readonly List<GlbMaterial> Materials = new List<GlbMaterial>();
        public readonly List<GlbTexture> Textures = new List<GlbTexture>();
        public readonly List<GlbImage> Images = new List<GlbImage>();
        public GlbSkin Skin;
        public int[] Roots = new int[0];
        public string Generator = "";

        public int TriangleCount()
        {
            int n = 0;
            foreach (var p in Primitives) n += p.Indices != null ? p.Indices.Length / 3 : p.VertexCount / 3;
            return n;
        }
    }

    /// <summary>
    /// Reads a binary glTF (.glb) into plain arrays. Deliberately self-contained: no package, no
    /// UnityEngine types, so the headless harness can parse the same files the game loads and prove
    /// the data is sane before anything renders it.
    /// </summary>
    public static class GlbLoader
    {
        public static GlbModel Load(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 20) throw new FormatException("file too small to be a glb");
            if (BitConverter.ToUInt32(bytes, 0) != 0x46546C67) throw new FormatException("not a glb (bad magic)");

            JsonValue root = null;
            byte[] bin = null;
            int offset = 12;
            while (offset + 8 <= bytes.Length)
            {
                uint len = BitConverter.ToUInt32(bytes, offset);
                uint type = BitConverter.ToUInt32(bytes, offset + 4);
                offset += 8;
                if (offset + (int)len > bytes.Length) len = (uint)(bytes.Length - offset);
                if (type == 0x4E4F534A) root = JsonValue.Parse(System.Text.Encoding.UTF8.GetString(bytes, offset, (int)len));
                else if (type == 0x004E4942) { bin = new byte[len]; Array.Copy(bytes, offset, bin, 0, (int)len); }
                offset += (int)len;
            }
            if (root == null) throw new FormatException("glb has no JSON chunk");

            var model = new GlbModel();
            model.Generator = root["asset"]?["generator"]?.AsString("") ?? "";

            // --- buffers (glb always embeds buffer 0 in the BIN chunk) ---
            JsonValue buffers = root["buffers"];
            var bufferBytes = new List<byte[]>();
            if (buffers != null)
            {
                for (int i = 0; i < buffers.Count; i++)
                {
                    JsonValue b = buffers[i];
                    string uri = b?["uri"]?.AsString(null);
                    if (uri == null) bufferBytes.Add(bin);
                    else bufferBytes.Add(null);   // external files are not supported on purpose
                }
            }

            // --- buffer views ---
            JsonValue views = root["bufferViews"];
            var viewOffset = new List<int>();
            var viewLength = new List<int>();
            var viewStride = new List<int>();
            var viewBuffer = new List<int>();
            if (views != null)
            {
                for (int i = 0; i < views.Count; i++)
                {
                    viewOffset.Add(views[i]?["byteOffset"]?.AsInt(0) ?? 0);
                    viewLength.Add(views[i]?["byteLength"]?.AsInt(0) ?? 0);
                    viewStride.Add(views[i]?["byteStride"]?.AsInt(0) ?? 0);
                    viewBuffer.Add(views[i]?["buffer"]?.AsInt(0) ?? 0);
                }
            }

            // --- accessors ---
            JsonValue accessors = root["accessors"];
            int accCount = accessors?.Count ?? 0;
            var acc = new AccessorInfo[accCount];
            for (int i = 0; i < accCount; i++)
            {
                JsonValue a = accessors[i];
                acc[i] = new AccessorInfo
                {
                    BufferView = a?["bufferView"]?.AsInt(-1) ?? -1,
                    ByteOffset = a?["byteOffset"]?.AsInt(0) ?? 0,
                    ComponentType = a?["componentType"]?.AsInt(0) ?? 0,
                    Count = a?["count"]?.AsInt(0) ?? 0,
                    Type = a?["type"]?.AsString("SCALAR") ?? "SCALAR",
                    Normalized = a?["normalized"] != null && a["normalized"].Type == JsonValue.Kind.Bool && a["normalized"].Bool,
                };
            }

            float[] ReadFloats(int index)
            {
                if (index < 0 || index >= accCount) return null;
                AccessorInfo a = acc[index];
                int comps = Components(a.Type);
                var outv = new float[a.Count * comps];
                if (a.BufferView < 0) return outv;
                byte[] buf = bufferBytes[viewBuffer[a.BufferView]];
                if (buf == null) return outv;
                int stride = viewStride[a.BufferView] > 0 ? viewStride[a.BufferView] : comps * SizeOf(a.ComponentType);
                int start = viewOffset[a.BufferView] + a.ByteOffset;
                for (int i = 0; i < a.Count; i++)
                {
                    int p = start + i * stride;
                    for (int c = 0; c < comps; c++)
                        outv[i * comps + c] = ReadComponent(buf, p + c * SizeOf(a.ComponentType), a.ComponentType, a.Normalized);
                }
                return outv;
            }

            int[] ReadInts(int index)
            {
                if (index < 0 || index >= accCount) return null;
                AccessorInfo a = acc[index];
                int comps = Components(a.Type);
                var outv = new int[a.Count * comps];
                if (a.BufferView < 0) return outv;
                byte[] buf = bufferBytes[viewBuffer[a.BufferView]];
                if (buf == null) return outv;
                int stride = viewStride[a.BufferView] > 0 ? viewStride[a.BufferView] : comps * SizeOf(a.ComponentType);
                int start = viewOffset[a.BufferView] + a.ByteOffset;
                for (int i = 0; i < a.Count; i++)
                {
                    int p = start + i * stride;
                    for (int c = 0; c < comps; c++)
                        outv[i * comps + c] = (int)ReadComponent(buf, p + c * SizeOf(a.ComponentType), a.ComponentType, false);
                }
                return outv;
            }

            // --- images and textures ---
            JsonValue images = root["images"];
            if (images != null)
            {
                for (int i = 0; i < images.Count; i++)
                {
                    var img = new GlbImage { MimeType = images[i]?["mimeType"]?.AsString("") ?? "" };
                    int bv = images[i]?["bufferView"]?.AsInt(-1) ?? -1;
                    if (bv >= 0)
                    {
                        byte[] buf = bufferBytes[viewBuffer[bv]];
                        if (buf != null)
                        {
                            img.Data = new byte[viewLength[bv]];
                            Array.Copy(buf, viewOffset[bv], img.Data, 0, viewLength[bv]);
                        }
                    }
                    model.Images.Add(img);
                }
            }
            JsonValue textures = root["textures"];
            if (textures != null)
            {
                for (int i = 0; i < textures.Count; i++)
                {
                    // EXT_texture_webp keeps the image index inside the extension, not in "source"
                    int src = textures[i]?["source"]?.AsInt(-1) ?? -1;
                    if (src < 0) src = textures[i]?["extensions"]?["EXT_texture_webp"]?["source"]?.AsInt(-1) ?? -1;
                    if (src < 0) src = textures[i]?["extensions"]?["KHR_texture_basisu"]?["source"]?.AsInt(-1) ?? -1;
                    model.Textures.Add(new GlbTexture { Source = src });
                }
            }

            // --- materials ---
            JsonValue materials = root["materials"];
            if (materials != null)
            {
                for (int i = 0; i < materials.Count; i++)
                {
                    JsonValue m = materials[i];
                    JsonValue pbr = m?["pbrMetallicRoughness"];
                    var mat = new GlbMaterial
                    {
                        Name = m?["name"]?.AsString("") ?? "",
                        Metallic = pbr?["metallicFactor"]?.AsFloat(1f) ?? 1f,
                        Roughness = pbr?["roughnessFactor"]?.AsFloat(1f) ?? 1f,
                        DoubleSided = m?["doubleSided"] != null && m["doubleSided"].Type == JsonValue.Kind.Bool && m["doubleSided"].Bool,
                    };
                    JsonValue bc = pbr?["baseColorFactor"];
                    if (bc != null && bc.Type == JsonValue.Kind.Array && bc.Count >= 4)
                        mat.BaseColor = new[] { bc[0].AsFloat(1f), bc[1].AsFloat(1f), bc[2].AsFloat(1f), bc[3].AsFloat(1f) };
                    JsonValue bct = pbr?["baseColorTexture"];
                    if (bct != null) mat.BaseColorTexture = bct["index"]?.AsInt(-1) ?? -1;
                    model.Materials.Add(mat);
                }
            }

            // --- meshes into primitives ---
            JsonValue meshes = root["meshes"];
            var meshStart = new List<int>();
            var meshCount = new List<int>();
            if (meshes != null)
            {
                for (int i = 0; i < meshes.Count; i++)
                {
                    meshStart.Add(model.Primitives.Count);
                    JsonValue prims = meshes[i]?["primitives"];
                    int n = prims?.Count ?? 0;
                    for (int p = 0; p < n; p++)
                    {
                        JsonValue prim = prims[p];
                        JsonValue attr = prim?["attributes"];
                        var gp = new GlbPrimitive
                        {
                            Positions = ReadFloats(attr?["POSITION"]?.AsInt(-1) ?? -1),
                            Normals = ReadFloats(attr?["NORMAL"]?.AsInt(-1) ?? -1),
                            Uvs = ReadFloats(attr?["TEXCOORD_0"]?.AsInt(-1) ?? -1),
                            Joints = ReadInts(attr?["JOINTS_0"]?.AsInt(-1) ?? -1),
                            Weights = ReadFloats(attr?["WEIGHTS_0"]?.AsInt(-1) ?? -1),
                            Indices = ReadInts(prim?["indices"]?.AsInt(-1) ?? -1),
                            Material = prim?["material"]?.AsInt(-1) ?? -1,
                        };
                        if (gp.Indices == null) gp.Indices = Sequential(gp.VertexCount);
                        model.Primitives.Add(gp);
                    }
                    meshCount.Add(model.Primitives.Count - meshStart[i]);
                }
            }

            // --- nodes ---
            JsonValue nodes = root["nodes"];
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    JsonValue n = nodes[i];
                    var node = new GlbNode { Name = n?["name"]?.AsString("") ?? "" };
                    if (n?["children"] != null)
                    {
                        var kids = new int[n["children"].Count];
                        for (int k = 0; k < kids.Length; k++) kids[k] = n["children"][k].AsInt();
                        node.Children = kids;
                    }
                    node.Translation = ReadVec(n?["translation"], 3, new[] { 0f, 0f, 0f });
                    node.Rotation = ReadVec(n?["rotation"], 4, new[] { 0f, 0f, 0f, 1f });
                    node.Scale = ReadVec(n?["scale"], 3, new[] { 1f, 1f, 1f });
                    node.Mesh = n?["mesh"]?.AsInt(-1) ?? -1;
                    node.Skin = n?["skin"]?.AsInt(-1) ?? -1;
                    if (node.Mesh >= 0 && node.Mesh < meshStart.Count)
                    {
                        node.PrimitiveStart = meshStart[node.Mesh];
                        node.PrimitiveCount = meshCount[node.Mesh];
                    }
                    model.Nodes.Add(node);
                }
            }

            // --- skin ---
            JsonValue skins = root["skins"];
            if (skins != null && skins.Count > 0)
            {
                JsonValue s = skins[0];
                var skin = new GlbSkin { Skeleton = s?["skeleton"]?.AsInt(-1) ?? -1 };
                if (s?["joints"] != null)
                {
                    var j = new int[s["joints"].Count];
                    for (int k = 0; k < j.Length; k++) j[k] = s["joints"][k].AsInt();
                    skin.Joints = j;
                }
                skin.InverseBind = ReadFloats(s?["inverseBindMatrices"]?.AsInt(-1) ?? -1) ?? new float[0];
                model.Skin = skin;
            }

            // --- scene roots ---
            int sceneIndex = root["scene"]?.AsInt(0) ?? 0;
            JsonValue scenes = root["scenes"];
            JsonValue scene = scenes?[sceneIndex];
            if (scene?["nodes"] != null)
            {
                var r = new int[scene["nodes"].Count];
                for (int k = 0; k < r.Length; k++) r[k] = scene["nodes"][k].AsInt();
                model.Roots = r;
            }
            return model;
        }

        private static int[] Sequential(int n)
        {
            var a = new int[n];
            for (int i = 0; i < n; i++) a[i] = i;
            return a;
        }

        private static float[] ReadVec(JsonValue v, int n, float[] fallback)
        {
            if (v == null || v.Type != JsonValue.Kind.Array || v.Count < n) return fallback;
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = v[i].AsFloat(fallback[i]);
            return a;
        }

        private static int Components(string type)
        {
            switch (type)
            {
                case "SCALAR": return 1;
                case "VEC2": return 2;
                case "VEC3": return 3;
                case "VEC4": return 4;
                case "MAT2": return 4;
                case "MAT3": return 9;
                case "MAT4": return 16;
                default: return 1;
            }
        }

        private static int SizeOf(int componentType)
        {
            switch (componentType)
            {
                case 5120: return 1;  // byte
                case 5121: return 1;  // ubyte
                case 5122: return 2;  // short
                case 5123: return 2;  // ushort
                case 5125: return 4;  // uint
                case 5126: return 4;  // float
                default: return 4;
            }
        }

        private static float ReadComponent(byte[] buf, int p, int componentType, bool normalized)
        {
            switch (componentType)
            {
                case 5120: { sbyte v = (sbyte)buf[p]; return normalized ? Math.Max(v / 127f, -1f) : v; }
                case 5121: { byte v = buf[p]; return normalized ? v / 255f : v; }
                case 5122: { short v = BitConverter.ToInt16(buf, p); return normalized ? Math.Max(v / 32767f, -1f) : v; }
                case 5123: { ushort v = BitConverter.ToUInt16(buf, p); return normalized ? v / 65535f : v; }
                case 5125: return BitConverter.ToUInt32(buf, p);
                default: return BitConverter.ToSingle(buf, p);
            }
        }

        private struct AccessorInfo
        {
            public int BufferView;
            public int ByteOffset;
            public int ComponentType;
            public int Count;
            public string Type;
            public bool Normalized;
        }
    }
}
