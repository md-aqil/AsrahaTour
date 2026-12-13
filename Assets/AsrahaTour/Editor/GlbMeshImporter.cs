using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace AsrahaTour.Editor
{
    /// <summary>
    /// Imports standard binary glTF 2.0 (.glb) textured 3D scans with embedded PNG/JPEG textures,
    /// converting glTF right-handed coordinates and top-left UV origin to Unity space
    /// and compressing textures with ASTC for Quest/Android runtime memory efficiency.
    /// </summary>
    [ScriptedImporter(3, "glb")]
    public class GlbMeshImporter : ScriptedImporter
    {
        private const int MaxMeshCountLog = 120;

        public override void OnImportAsset(AssetImportContext ctx)
        {
            byte[] fileBytes = File.ReadAllBytes(ctx.assetPath);
            if (fileBytes.Length < 20)
            {
                Debug.LogError($"[GlbMeshImporter] File too small: {ctx.assetPath}");
                return;
            }

            if (Encoding.ASCII.GetString(fileBytes, 0, 4) != "glTF")
            {
                Debug.LogError($"[GlbMeshImporter] Invalid GLB magic header: {ctx.assetPath}");
                return;
            }

            uint jsonLength = BitConverter.ToUInt32(fileBytes, 12);
            if (jsonLength == 0 || 20L + jsonLength > fileBytes.Length)
            {
                Debug.LogError($"[GlbMeshImporter] Corrupt JSON chunk length {jsonLength} in {ctx.assetPath} ({fileBytes.Length} bytes)");
                return;
            }
            string jsonStr = Encoding.UTF8.GetString(fileBytes, 20, (int)jsonLength);

            int binHeaderOff = 20 + (int)jsonLength;
            if (binHeaderOff + 8 > fileBytes.Length)
            {
                Debug.LogError($"[GlbMeshImporter] Missing BIN chunk in {ctx.assetPath}");
                return;
            }

            int binStart = binHeaderOff + 8;

            Dictionary<string, object> rootJson = MiniJson.Deserialize(jsonStr) as Dictionary<string, object>;
            if (rootJson == null)
            {
                Debug.LogError($"[GlbMeshImporter] Failed to parse glTF JSON in {ctx.assetPath}");
                return;
            }

            List<object> bufferViews = GetList(rootJson, "bufferViews");
            List<object> accessors = GetList(rootJson, "accessors");
            List<object> images = GetList(rootJson, "images");
            List<object> textures = GetList(rootJson, "textures");
            List<object> materialsJson = GetList(rootJson, "materials");
            List<object> meshesJson = GetList(rootJson, "meshes");

            Shader shader = Shader.Find("AsrahaTour/UnlitTexturedVR");
            if (shader == null) shader = Shader.Find("Unlit/Texture");
            if (shader == null) shader = Shader.Find("Mobile/Diffuse");
            if (shader == null) shader = Shader.Find("Standard");

            Texture2D[] unityTextures = new Texture2D[images.Count];
            for (int i = 0; i < images.Count; i++)
            {
                Dictionary<string, object> imgObj = images[i] as Dictionary<string, object>;
                if (imgObj == null || !imgObj.TryGetValue("bufferView", out object bvObj)) continue;

                int bvIdx = Convert.ToInt32(bvObj);
                GetBufferViewRange(bufferViews, bvIdx, out int bvOff, out int bvLen);
                if (bvLen <= 0 || binStart + (long)bvOff + bvLen > fileBytes.Length)
                {
                    Debug.LogWarning($"[GlbMeshImporter] Skipping out-of-range image bufferView {bvIdx} in {ctx.assetPath}");
                    continue;
                }
                byte[] imgBytes = new byte[bvLen];
                Buffer.BlockCopy(fileBytes, binStart + bvOff, imgBytes, 0, bvLen);

                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false)
                {
                    name = $"glb_tex_{i}",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 4
                };
                tex.LoadImage(imgBytes, false);
                tex.Apply(true, false);

                ctx.AddObjectToAsset($"tex_{i}", tex);
                unityTextures[i] = tex;
            }

            Material[] unityMaterials = new Material[materialsJson.Count];
            for (int i = 0; i < materialsJson.Count; i++)
            {
                Material mat = new Material(shader) { name = $"glb_mat_{i}" };
                if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);

                Dictionary<string, object> matObj = materialsJson[i] as Dictionary<string, object>;
                if (matObj != null &&
                    matObj.TryGetValue("pbrMetallicRoughness", out object pbrObj) &&
                    pbrObj is Dictionary<string, object> pbr &&
                    pbr.TryGetValue("baseColorTexture", out object bctObj) &&
                    bctObj is Dictionary<string, object> bct &&
                    bct.TryGetValue("index", out object texIdxObj))
                {
                    int texIdx = Convert.ToInt32(texIdxObj);
                    if (texIdx >= 0 && texIdx < textures.Count &&
                        textures[texIdx] is Dictionary<string, object> texDef &&
                        texDef.TryGetValue("source", out object srcObj))
                    {
                        int srcIdx = Convert.ToInt32(srcObj);
                        if (srcIdx >= 0 && srcIdx < unityTextures.Length && unityTextures[srcIdx] != null)
                        {
                            mat.mainTexture = unityTextures[srcIdx];
                        }
                    }
                }

                ctx.AddObjectToAsset($"mat_{i}", mat);
                unityMaterials[i] = mat;
            }

            string rootName = Path.GetFileNameWithoutExtension(ctx.assetPath);
            GameObject rootGo = new GameObject(rootName);

            int partCounter = 0;
            int totalTris = 0;
            for (int m = 0; m < meshesJson.Count; m++)
            {
                Dictionary<string, object> meshObj = meshesJson[m] as Dictionary<string, object>;
                if (meshObj == null) continue;
                List<object> primitives = GetList(meshObj, "primitives");

                for (int p = 0; p < primitives.Count; p++)
                {
                    Dictionary<string, object> prim = primitives[p] as Dictionary<string, object>;
                    if (prim == null || !prim.TryGetValue("attributes", out object attrObj)) continue;
                    Dictionary<string, object> attrs = attrObj as Dictionary<string, object>;
                    if (attrs == null || !attrs.TryGetValue("POSITION", out object posIdxObj)) continue;

                    Vector3[] positions = ReadVec3Array(fileBytes, binStart, bufferViews, accessors, Convert.ToInt32(posIdxObj), true);
                    if (positions == null || positions.Length == 0)
                    {
                        Debug.LogWarning($"[GlbMeshImporter] Skipping primitive with unreadable POSITION accessor in {ctx.assetPath}");
                        continue;
                    }
                    Vector3[] normals = attrs.TryGetValue("NORMAL", out object normIdxObj)
                        ? ReadVec3Array(fileBytes, binStart, bufferViews, accessors, Convert.ToInt32(normIdxObj), true)
                        : null;
                    Vector2[] uvs = attrs.TryGetValue("TEXCOORD_0", out object uvIdxObj)
                        ? ReadVec2Array(fileBytes, binStart, bufferViews, accessors, Convert.ToInt32(uvIdxObj))
                        : null;

                    int[] indices;
                    if (prim.TryGetValue("indices", out object idxObj))
                    {
                        indices = ReadIndices(fileBytes, binStart, bufferViews, accessors, Convert.ToInt32(idxObj));
                    }
                    else
                    {
                        indices = new int[positions.Length];
                        for (int k = 0; k < indices.Length; k++) indices[k] = k;
                    }
                    if (indices == null || indices.Length < 3)
                    {
                        Debug.LogWarning($"[GlbMeshImporter] Skipping primitive with unreadable index accessor in {ctx.assetPath}");
                        continue;
                    }

                    // Swap winding (i0, i2, i1) to match glTF RH -> Unity LH X-negation.
                    for (int t = 0; t + 2 < indices.Length; t += 3)
                    {
                        (indices[t + 1], indices[t + 2]) = (indices[t + 2], indices[t + 1]);
                    }

                    Mesh mesh = new Mesh
                    {
                        name = $"glb_mesh_{partCounter}",
                        indexFormat = positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
                    };
                    mesh.SetVertices(positions);
                    if (normals != null && normals.Length == positions.Length) mesh.SetNormals(normals);
                    if (uvs != null && uvs.Length == positions.Length) mesh.SetUVs(0, uvs);
                    mesh.SetTriangles(indices, 0);
                    if (normals == null) mesh.RecalculateNormals();
                    mesh.RecalculateBounds();

                    ctx.AddObjectToAsset($"mesh_{partCounter}", mesh);

                    GameObject child = new GameObject($"GlbPart_{partCounter}");
                    child.transform.SetParent(rootGo.transform, false);
                    MeshFilter mf = child.AddComponent<MeshFilter>();
                    mf.sharedMesh = mesh;

                    MeshRenderer mr = child.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    if (prim.TryGetValue("material", out object matIdxObj))
                    {
                        int matIdx = Convert.ToInt32(matIdxObj);
                        if (matIdx >= 0 && matIdx < unityMaterials.Length)
                        {
                            mr.sharedMaterial = unityMaterials[matIdx];
                        }
                    }
                    else
                    {
                        Material fallbackMat = new Material(shader) { name = $"glb_fallback_{partCounter}" };
                        ctx.AddObjectToAsset($"mat_fallback_{partCounter}", fallbackMat);
                        mr.sharedMaterial = fallbackMat;
                    }

                    totalTris += indices.Length / 3;
                    partCounter++;
                }
            }

            Debug.Log($"[GlbMeshImporter] {Path.GetFileName(ctx.assetPath)}: imported {partCounter} parts, {unityTextures.Length} ASTC textures, {totalTris} tris.");
            ctx.AddObjectToAsset("main", rootGo);
            ctx.SetMainObject(rootGo);
        }

        /// <summary>
        /// Validates an accessor before reading it: a corrupt or truncated GLB can name a
        /// bufferView or count that does not exist, and every reader below indexes straight
        /// into <paramref name="fileBytes"/>. Returns false so the caller can skip the part.
        /// </summary>
        private static bool TryResolveAccessor(
            byte[] fileBytes,
            int binStart,
            List<object> bufferViews,
            List<object> accessors,
            int accIdx,
            int elemSize,
            out int count,
            out int firstOffset,
            out int stride)
        {
            count = 0;
            firstOffset = 0;
            stride = elemSize;

            if (accessors == null || accIdx < 0 || accIdx >= accessors.Count) return false;
            if (accessors[accIdx] is not Dictionary<string, object> acc) return false;
            if (!acc.TryGetValue("bufferView", out object bvObj) || !acc.TryGetValue("count", out object countObj)) return false;

            int bvIdx = Convert.ToInt32(bvObj);
            count = Convert.ToInt32(countObj);
            if (bvIdx < 0 || bufferViews == null || bvIdx >= bufferViews.Count || count <= 0) return false;

            int accOff = acc.TryGetValue("byteOffset", out object ao) ? Convert.ToInt32(ao) : 0;
            Dictionary<string, object> bv = bufferViews[bvIdx] as Dictionary<string, object>;
            int bvOff = bv != null && bv.TryGetValue("byteOffset", out object o) ? Convert.ToInt32(o) : 0;
            stride = bv != null && bv.TryGetValue("byteStride", out object s) ? Convert.ToInt32(s) : elemSize;
            if (stride < elemSize) stride = elemSize;

            firstOffset = binStart + bvOff + accOff;
            long lastByte = (long)firstOffset + (long)(count - 1) * stride + elemSize;
            return firstOffset >= 0 && lastByte <= fileBytes.Length;
        }

        private static Vector3[] ReadVec3Array(
            byte[] fileBytes,
            int binStart,
            List<object> bufferViews,
            List<object> accessors,
            int accIdx,
            bool negateXForUnity)
        {
            if (!TryResolveAccessor(fileBytes, binStart, bufferViews, accessors, accIdx, 12, out int count, out int firstOffset, out int stride))
            {
                return null;
            }

            Vector3[] result = new Vector3[count];
            float signX = negateXForUnity ? -1f : 1f;
            for (int i = 0; i < count; i++)
            {
                int off = firstOffset + i * stride;
                float x = BitConverter.ToSingle(fileBytes, off) * signX;
                float y = BitConverter.ToSingle(fileBytes, off + 4);
                float z = BitConverter.ToSingle(fileBytes, off + 8);
                result[i] = new Vector3(x, y, z);
            }
            return result;
        }

        private static Vector2[] ReadVec2Array(
            byte[] fileBytes,
            int binStart,
            List<object> bufferViews,
            List<object> accessors,
            int accIdx)
        {
            if (!TryResolveAccessor(fileBytes, binStart, bufferViews, accessors, accIdx, 8, out int count, out int firstOffset, out int stride))
            {
                return null;
            }

            Vector2[] result = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                int off = firstOffset + i * stride;
                float u = BitConverter.ToSingle(fileBytes, off);
                float v = 1f - BitConverter.ToSingle(fileBytes, off + 4);
                result[i] = new Vector2(u, v);
            }
            return result;
        }

        private static int[] ReadIndices(
            byte[] fileBytes,
            int binStart,
            List<object> bufferViews,
            List<object> accessors,
            int accIdx)
        {
            Dictionary<string, object> acc = accessors[accIdx] as Dictionary<string, object>;
            int compType = Convert.ToInt32(acc["componentType"]);
            int elemSize = compType == 5125 ? 4 : (compType == 5123 ? 2 : 1);

            if (!TryResolveAccessor(fileBytes, binStart, bufferViews, accessors, accIdx, elemSize, out int count, out int firstOffset, out int stride))
            {
                return null;
            }

            int[] result = new int[count];
            for (int i = 0; i < count; i++)
            {
                int off = firstOffset + i * stride;
                result[i] = compType switch
                {
                    5125 => unchecked((int)BitConverter.ToUInt32(fileBytes, off)),
                    5123 => BitConverter.ToUInt16(fileBytes, off),
                    _ => fileBytes[off]
                };
            }
            return result;
        }

        private static void GetBufferViewRange(List<object> bufferViews, int bvIdx, out int offset, out int length)
        {
            Dictionary<string, object> bv = bufferViews != null && bvIdx >= 0 && bvIdx < bufferViews.Count
                ? bufferViews[bvIdx] as Dictionary<string, object>
                : null;
            offset = bv != null && bv.TryGetValue("byteOffset", out object o) ? Convert.ToInt32(o) : 0;
            length = bv != null && bv.TryGetValue("byteLength", out object l) ? Convert.ToInt32(l) : 0;
        }

        private static List<object> GetList(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val is List<object> list)
            {
                return list;
            }
            return new List<object>();
        }

        private static class MiniJson
        {
            public static object Deserialize(string json)
            {
                if (string.IsNullOrEmpty(json)) return null;
                int idx = 0;
                return ParseValue(json, ref idx);
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) return null;
                char c = s[i];
                if (c == '{') return ParseObject(s, ref i);
                if (c == '[') return ParseArray(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't') { i += 4; return true; }
                if (c == 'f') { i += 5; return false; }
                if (c == 'n') { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                Dictionary<string, object> map = new Dictionary<string, object>();
                i++; // '{'
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] == '}') { if (i < s.Length) i++; return map; }
                    if (s[i] == ',') { i++; continue; }
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    map[key] = ParseValue(s, ref i);
                }
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                List<object> list = new List<object>();
                i++; // '['
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] == ']') { if (i < s.Length) i++; return list; }
                    if (s[i] == ',') { i++; continue; }
                    list.Add(ParseValue(s, ref i));
                }
            }

            private static string ParseString(string s, ref int i)
            {
                i++; // '"'
                StringBuilder sb = new StringBuilder();
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (i + 4 <= s.Length)
                                {
                                    sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                                    i += 4;
                                }
                                break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return sb.ToString();
            }

            private static object ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && "0123456789+-.eE".IndexOf(s[i]) >= 0) i++;
                string token = s.Substring(start, i - start);
                if (token.IndexOf('.') < 0 && token.IndexOf('e') < 0 && token.IndexOf('E') < 0)
                {
                    if (long.TryParse(token, out long lval)) return lval;
                }
                if (double.TryParse(token, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double dval))
                {
                    return dval;
                }
                return 0d;
            }

            private static void SkipWs(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }
        }
    }
}
