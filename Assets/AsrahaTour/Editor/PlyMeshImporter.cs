using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace AsrahaTour.Editor
{
    /// <summary>
    /// Imports binary little-endian PLY NeRF/Open3D meshes with vertex colors,
    /// converting right-handed coordinates to Unity left-handed space and chunking
    /// into 16-bit index spatial sub-meshes for Quest 2 performance.
    /// </summary>
    [ScriptedImporter(6, "ply")]
    public class PlyMeshImporter : ScriptedImporter
    {
        private const int GridDivisions = 4;
        private const int MaxChunkVertices = 60000;
        private const float MaxCleanTriangleEdge = 0.42f;
        private const int MinLitTriRgbSum = 36;

        private enum ScalarType { None, Float32, Float64, UInt8, Int32, UInt32 }

        private struct VertexProp
        {
            public string Name;
            public ScalarType Type;
            public int Offset;
            public int Size;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            using FileStream fs = File.OpenRead(ctx.assetPath);
            using BinaryReader reader = new BinaryReader(fs);

            if (!TryReadHeader(fs, out int vertexCount, out int faceCount, out int vertexStride,
                    out List<VertexProp> props, out ScalarType faceCountType, out ScalarType faceIndexType))
            {
                // Gaussian Splat .ply files have 0 faces and custom SH/opacity properties; skip mesh import cleanly.
                if (vertexCount > 0 && faceCount == 0)
                {
                    GameObject placeholder = new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
                    ctx.AddObjectToAsset("main", placeholder);
                    ctx.SetMainObject(placeholder);
                    return;
                }
                Debug.LogError($"[PlyMeshImporter] Unsupported PLY header in {ctx.assetPath}");
                return;
            }

            // The header can claim more vertices than the file actually holds, and
            // ReadBytes returns a short array at EOF instead of throwing. Every read
            // below indexes straight into vBuf, so validate before allocating on it.
            long expectedBytes = (long)vertexCount * vertexStride;
            if (expectedBytes <= 0 || expectedBytes > fs.Length)
            {
                Debug.LogError($"[PlyMeshImporter] Truncated or oversized vertex block in {ctx.assetPath}: "
                    + $"header declares {vertexCount} verts x {vertexStride} B = {expectedBytes} B, file has {fs.Length} B");
                return;
            }

            Vector3[] allPositions = new Vector3[vertexCount];
            Color32[] allColors = new Color32[vertexCount];

            FindProp(props, "x", out VertexProp px);
            FindProp(props, "y", out VertexProp py);
            FindProp(props, "z", out VertexProp pz);
            bool hasR = FindProp(props, "red", out VertexProp pr);
            bool hasG = FindProp(props, "green", out VertexProp pg);
            bool hasB = FindProp(props, "blue", out VertexProp pb);

            byte[] vBuf = reader.ReadBytes((int)expectedBytes);
            if (vBuf.Length < expectedBytes)
            {
                Debug.LogError($"[PlyMeshImporter] Short vertex block in {ctx.assetPath}: expected {expectedBytes} B, read {vBuf.Length} B");
                return;
            }

            Vector3 minB = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxB = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            List<float> litYs = new List<float>(vertexCount / 2);
            float maxAbsXZ = 0f;

            for (int i = 0; i < vertexCount; i++)
            {
                int baseOff = i * vertexStride;
                float vx = ReadCoord(vBuf, baseOff + px.Offset, px.Type);
                float vy = ReadCoord(vBuf, baseOff + py.Offset, py.Type);
                float vz = ReadCoord(vBuf, baseOff + pz.Offset, pz.Type);

                // Convert Open3D right-handed space into Unity left-handed coordinates.
                Vector3 pos = new Vector3(vx, vy, -vz);
                allPositions[i] = pos;
                maxAbsXZ = Mathf.Max(maxAbsXZ, Mathf.Max(Mathf.Abs(pos.x), Mathf.Abs(pos.z)));

                byte r = hasR ? ReadColorByte(vBuf, baseOff + pr.Offset, pr.Type) : (byte)255;
                byte g = hasG ? ReadColorByte(vBuf, baseOff + pg.Offset, pg.Type) : (byte)255;
                byte b = hasB ? ReadColorByte(vBuf, baseOff + pb.Offset, pb.Type) : (byte)255;
                allColors[i] = new Color32(r, g, b, 255);

                if (r + g + b >= 60)
                {
                    litYs.Add(pos.y);
                }
            }

            bool clipCubeShell = maxAbsXZ >= 19.2f;
            float shellLimitXZ = maxAbsXZ - 1.5f;
            float minCleanY = float.MinValue;
            float maxCleanY = float.MaxValue;
            float groundMedianY = 0f;
            if (litYs.Count > 64)
            {
                litYs.Sort();
                groundMedianY = litYs[Mathf.Clamp(Mathf.FloorToInt(litYs.Count * 0.35f), 0, litYs.Count - 1)];
                minCleanY = litYs[Mathf.Clamp(Mathf.FloorToInt(litYs.Count * 0.03f), 0, litYs.Count - 1)] - 1.8f;
                maxCleanY = litYs[Mathf.Clamp(Mathf.FloorToInt(litYs.Count * 0.995f), 0, litYs.Count - 1)] + 1.5f;
                LevelGroundPlane(allPositions, allColors, vertexCount, groundMedianY);
            }

            List<int> rawFaceIndices = new List<int>(faceCount * 3);
            for (int f = 0; f < faceCount; f++)
            {
                int count = ReadInt(reader, faceCountType);
                if (count < 3)
                {
                    for (int k = 0; k < count; k++) ReadInt(reader, faceIndexType);
                    continue;
                }

                int i0 = ReadInt(reader, faceIndexType);
                int i1 = ReadInt(reader, faceIndexType);
                int i2 = ReadInt(reader, faceIndexType);
                for (int k = 3; k < count; k++) ReadInt(reader, faceIndexType);

                if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= vertexCount || i1 >= vertexCount || i2 >= vertexCount)
                    continue;

                // Reverse winding (i0, i2, i1) to match Z-mirrored LH coordinate conversion.
                rawFaceIndices.Add(i0);
                rawFaceIndices.Add(i2);
                rawFaceIndices.Add(i1);
            }

            PropagateGroundColors(allPositions, allColors, rawFaceIndices, vertexCount, groundMedianY - 1.8f, groundMedianY + 2.2f);

            List<int> rawTris = new List<int>(rawFaceIndices.Count);
            int skippedArtifacts = 0;
            float maxEdgeSq = MaxCleanTriangleEdge * MaxCleanTriangleEdge;

            for (int t = 0; t < rawFaceIndices.Count; t += 3)
            {
                int i0 = rawFaceIndices[t];
                int i1 = rawFaceIndices[t + 1];
                int i2 = rawFaceIndices[t + 2];

                Vector3 p0 = allPositions[i0];
                Vector3 p1 = allPositions[i1];
                Vector3 p2 = allPositions[i2];

                if (clipCubeShell &&
                    (Mathf.Abs(p0.x) > shellLimitXZ || Mathf.Abs(p0.z) > shellLimitXZ ||
                     Mathf.Abs(p1.x) > shellLimitXZ || Mathf.Abs(p1.z) > shellLimitXZ ||
                     Mathf.Abs(p2.x) > shellLimitXZ || Mathf.Abs(p2.z) > shellLimitXZ))
                {
                    skippedArtifacts++;
                    continue;
                }

                if (p0.y < minCleanY || p1.y < minCleanY || p2.y < minCleanY ||
                    p0.y > maxCleanY || p1.y > maxCleanY || p2.y > maxCleanY)
                {
                    skippedArtifacts++;
                    continue;
                }

                int s0 = allColors[i0].r + allColors[i0].g + allColors[i0].b;
                int s1 = allColors[i1].r + allColors[i1].g + allColors[i1].b;
                int s2 = allColors[i2].r + allColors[i2].g + allColors[i2].b;
                if (Mathf.Min(s0, Mathf.Min(s1, s2)) < MinLitTriRgbSum)
                {
                    skippedArtifacts++;
                    continue;
                }

                if ((p1 - p0).sqrMagnitude > maxEdgeSq ||
                    (p2 - p1).sqrMagnitude > maxEdgeSq ||
                    (p0 - p2).sqrMagnitude > maxEdgeSq)
                {
                    skippedArtifacts++;
                    continue;
                }

                minB = Vector3.Min(minB, Vector3.Min(p0, Vector3.Min(p1, p2)));
                maxB = Vector3.Max(maxB, Vector3.Max(p0, Vector3.Max(p1, p2)));

                rawTris.Add(i0);
                rawTris.Add(i1);
                rawTris.Add(i2);
            }

            List<int>[,] cellTris = new List<int>[GridDivisions, GridDivisions];
            for (int gx = 0; gx < GridDivisions; gx++)
            {
                for (int gz = 0; gz < GridDivisions; gz++)
                {
                    cellTris[gx, gz] = new List<int>();
                }
            }

            float spanX = Mathf.Max(0.001f, maxB.x - minB.x);
            float spanZ = Mathf.Max(0.001f, maxB.z - minB.z);

            for (int t = 0; t < rawTris.Count; t += 3)
            {
                int i0 = rawTris[t];
                int i1 = rawTris[t + 1];
                int i2 = rawTris[t + 2];

                Vector3 c = (allPositions[i0] + allPositions[i1] + allPositions[i2]) / 3f;
                int gx = Mathf.Clamp(Mathf.FloorToInt(((c.x - minB.x) / spanX) * GridDivisions), 0, GridDivisions - 1);
                int gz = Mathf.Clamp(Mathf.FloorToInt(((c.z - minB.z) / spanZ) * GridDivisions), 0, GridDivisions - 1);

                List<int> list = cellTris[gx, gz];
                list.Add(i0);
                list.Add(i1);
                list.Add(i2);
            }

            Debug.Log($"[PlyMeshImporter] {Path.GetFileName(ctx.assetPath)}: kept {rawTris.Count / 3} clean tris, stripped {skippedArtifacts} Open3D black/shell/spike tris.");

            Shader shader = Shader.Find("AsrahaTour/VertexColorNeRF");
            if (shader == null) shader = Shader.Find("Standard");
            Material mat = new Material(shader) { name = "NerfVertexColorMat" };
            ctx.AddObjectToAsset("nerf_mat", mat);

            string rootName = Path.GetFileNameWithoutExtension(ctx.assetPath);
            GameObject root = new GameObject(rootName);

            int chunkCounter = 0;
            for (int gx = 0; gx < GridDivisions; gx++)
            {
                for (int gz = 0; gz < GridDivisions; gz++)
                {
                    List<int> tris = cellTris[gx, gz];
                    if (tris.Count == 0) continue;

                    EmitChunks(root.transform, mat, ctx, allPositions, allColors, tris, ref chunkCounter);
                }
            }

            ctx.AddObjectToAsset("main", root);
            ctx.SetMainObject(root);
        }

        private static void EmitChunks(
            Transform parent,
            Material mat,
            AssetImportContext ctx,
            Vector3[] allPositions,
            Color32[] allColors,
            List<int> sourceTris,
            ref int chunkCounter)
        {
            Dictionary<int, int> remap = new Dictionary<int, int>(MaxChunkVertices);
            List<Vector3> chunkVerts = new List<Vector3>(MaxChunkVertices);
            List<Color32> chunkColors = new List<Color32>(MaxChunkVertices);
            List<int> chunkTris = new List<int>(sourceTris.Count);

            for (int t = 0; t < sourceTris.Count; t += 3)
            {
                int a = sourceTris[t];
                int b = sourceTris[t + 1];
                int c = sourceTris[t + 2];

                int needed = (remap.ContainsKey(a) ? 0 : 1) + (remap.ContainsKey(b) ? 0 : 1) + (remap.ContainsKey(c) ? 0 : 1);
                if (chunkVerts.Count + needed > MaxChunkVertices && chunkTris.Count > 0)
                {
                    CreateChunkObject(parent, mat, ctx, chunkVerts, chunkColors, chunkTris, chunkCounter++);
                    remap.Clear();
                    chunkVerts.Clear();
                    chunkColors.Clear();
                    chunkTris.Clear();
                }

                chunkTris.Add(MapVertex(a, allPositions, allColors, remap, chunkVerts, chunkColors));
                chunkTris.Add(MapVertex(b, allPositions, allColors, remap, chunkVerts, chunkColors));
                chunkTris.Add(MapVertex(c, allPositions, allColors, remap, chunkVerts, chunkColors));
            }

            if (chunkTris.Count > 0)
            {
                CreateChunkObject(parent, mat, ctx, chunkVerts, chunkColors, chunkTris, chunkCounter++);
            }
        }

        private static int MapVertex(
            int origIdx,
            Vector3[] allPositions,
            Color32[] allColors,
            Dictionary<int, int> remap,
            List<Vector3> chunkVerts,
            List<Color32> chunkColors)
        {
            if (remap.TryGetValue(origIdx, out int mapped)) return mapped;
            mapped = chunkVerts.Count;
            remap[origIdx] = mapped;
            chunkVerts.Add(allPositions[origIdx]);
            chunkColors.Add(allColors[origIdx]);
            return mapped;
        }

        private static void CreateChunkObject(
            Transform parent,
            Material mat,
            AssetImportContext ctx,
            List<Vector3> verts,
            List<Color32> colors,
            List<int> tris,
            int chunkIdx)
        {
            string chunkName = $"NerfChunk_{chunkIdx}";
            Mesh mesh = new Mesh
            {
                name = chunkName + "_Mesh",
                indexFormat = verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            ctx.AddObjectToAsset(chunkName + "_mesh", mesh);

            GameObject go = new GameObject(chunkName);
            go.transform.SetParent(parent, false);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
        }

        private static void LevelGroundPlane(Vector3[] positions, Color32[] colors, int vertexCount, float groundMedianY)
        {
            double sxx = 0, szz = 0, sxz = 0, sx = 0, sz = 0, sxy = 0, szy = 0, sy = 0;
            int count = 0;
            float lowY = groundMedianY - 2.0f;
            float highY = groundMedianY + 2.0f;

            for (int i = 0; i < vertexCount; i++)
            {
                Vector3 p = positions[i];
                if (p.y < lowY || p.y > highY) continue;
                if (Mathf.Abs(p.x) > 16f || Mathf.Abs(p.z) > 16f) continue;
                if (colors[i].r + colors[i].g + colors[i].b < 60) continue;

                count++;
                sxx += (double)p.x * p.x;
                szz += (double)p.z * p.z;
                sxz += (double)p.x * p.z;
                sx += p.x;
                sz += p.z;
                sxy += (double)p.x * p.y;
                szy += (double)p.z * p.y;
                sy += p.y;
            }

            if (count < 200) return;

            double mx = sx / count;
            double my = sy / count;
            double mz = sz / count;
            double covXX = sxx - count * mx * mx;
            double covZZ = szz - count * mz * mz;
            double covXZ = sxz - count * mx * mz;
            double covXY = sxy - count * mx * my;
            double covZY = szy - count * mz * my;

            double det = covXX * covZZ - covXZ * covXZ;
            if (Math.Abs(det) < 1e-6) return;

            float slopeX = (float)((covXY * covZZ - covZY * covXZ) / det);
            float slopeZ = (float)((covZY * covXX - covXY * covXZ) / det);
            if (Mathf.Abs(slopeX) > 0.45f || Mathf.Abs(slopeZ) > 0.45f) return;

            Vector3 groundNormal = new Vector3(-slopeX, 1f, -slopeZ).normalized;
            Quaternion levelRot = Quaternion.FromToRotation(groundNormal, Vector3.up);
            Vector3 pivot = new Vector3((float)mx, (float)my, (float)mz);

            for (int i = 0; i < vertexCount; i++)
            {
                positions[i] = pivot + levelRot * (positions[i] - pivot);
            }
        }

        private static void PropagateGroundColors(
            Vector3[] positions,
            Color32[] colors,
            List<int> tris,
            int vertexCount,
            float minGroundY,
            float maxGroundY)
        {
            List<int>[] adj = new List<int>[vertexCount];
            for (int t = 0; t < tris.Count; t += 3)
            {
                int a = tris[t];
                int b = tris[t + 1];
                int c = tris[t + 2];
                (adj[a] ??= new List<int>(6)).Add(b);
                adj[a].Add(c);
                (adj[b] ??= new List<int>(6)).Add(a);
                adj[b].Add(c);
                (adj[c] ??= new List<int>(6)).Add(a);
                adj[c].Add(b);
            }

            bool[] valid = new bool[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                valid[i] = (colors[i].r + colors[i].g + colors[i].b) >= MinLitTriRgbSum;
            }

            Color32[] nextColors = new Color32[vertexCount];
            bool[] nextValid = new bool[vertexCount];

            for (int pass = 0; pass < 8; pass++)
            {
                Array.Copy(colors, nextColors, vertexCount);
                Array.Copy(valid, nextValid, vertexCount);
                int filled = 0;

                for (int i = 0; i < vertexCount; i++)
                {
                    if (valid[i] || adj[i] == null) continue;
                    float y = positions[i].y;
                    if (y < minGroundY || y > maxGroundY) continue;

                    int sr = 0, sg = 0, sb = 0, cnt = 0;
                    List<int> nbs = adj[i];
                    for (int k = 0; k < nbs.Count; k++)
                    {
                        int nb = nbs[k];
                        if (!valid[nb]) continue;
                        sr += colors[nb].r;
                        sg += colors[nb].g;
                        sb += colors[nb].b;
                        cnt++;
                    }

                    if (cnt > 0)
                    {
                        nextColors[i] = new Color32((byte)(sr / cnt), (byte)(sg / cnt), (byte)(sb / cnt), 255);
                        nextValid[i] = true;
                        filled++;
                    }
                }

                Array.Copy(nextColors, colors, vertexCount);
                Array.Copy(nextValid, valid, vertexCount);
                if (filled == 0) break;
            }
        }

        private static bool TryReadHeader(
            FileStream fs,
            out int vertexCount,
            out int faceCount,
            out int vertexStride,
            out List<VertexProp> props,
            out ScalarType faceCountType,
            out ScalarType faceIndexType)
        {
            vertexCount = 0;
            faceCount = 0;
            vertexStride = 0;
            props = new List<VertexProp>();
            faceCountType = ScalarType.UInt8;
            faceIndexType = ScalarType.UInt32;

            bool isBinaryLE = false;
            string currentElement = "";

            while (true)
            {
                string line = ReadAsciiLine(fs);
                if (line == null) return false;
                if (line == "end_header") break;

                string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;

                if (parts[0] == "format" && parts.Length >= 2)
                {
                    isBinaryLE = parts[1] == "binary_little_endian";
                }
                else if (parts[0] == "element" && parts.Length >= 3)
                {
                    currentElement = parts[1];
                    if (currentElement == "vertex") int.TryParse(parts[2], out vertexCount);
                    else if (currentElement == "face") int.TryParse(parts[2], out faceCount);
                }
                else if (parts[0] == "property" && parts.Length >= 3)
                {
                    if (currentElement == "vertex")
                    {
                        ScalarType st = ParseScalarType(parts[1]);
                        int sz = SizeOf(st);
                        props.Add(new VertexProp
                        {
                            Name = parts[2],
                            Type = st,
                            Offset = vertexStride,
                            Size = sz
                        });
                        vertexStride += sz;
                    }
                    else if (currentElement == "face" && parts[1] == "list" && parts.Length >= 5)
                    {
                        faceCountType = ParseScalarType(parts[2]);
                        faceIndexType = ParseScalarType(parts[3]);
                    }
                }
            }

            return isBinaryLE && vertexCount > 0 && faceCount > 0 && vertexStride > 0;
        }

        private static string ReadAsciiLine(FileStream fs)
        {
            List<byte> bytes = new List<byte>(64);
            while (true)
            {
                int b = fs.ReadByte();
                if (b < 0) return bytes.Count > 0 ? Encoding.ASCII.GetString(bytes.ToArray()).Trim() : null;
                if (b == '\n') return Encoding.ASCII.GetString(bytes.ToArray()).Trim();
                if (b != '\r') bytes.Add((byte)b);
            }
        }

        private static bool FindProp(List<VertexProp> props, string name, out VertexProp found)
        {
            for (int i = 0; i < props.Count; i++)
            {
                if (props[i].Name == name)
                {
                    found = props[i];
                    return true;
                }
            }
            found = default;
            return false;
        }

        private static ScalarType ParseScalarType(string t) => t switch
        {
            "float" or "float32" => ScalarType.Float32,
            "double" or "float64" => ScalarType.Float64,
            "uchar" or "uint8" => ScalarType.UInt8,
            "int" or "int32" => ScalarType.Int32,
            "uint" or "uint32" => ScalarType.UInt32,
            _ => ScalarType.None
        };

        private static int SizeOf(ScalarType t) => t switch
        {
            ScalarType.Float32 => 4,
            ScalarType.Float64 => 8,
            ScalarType.UInt8 => 1,
            ScalarType.Int32 => 4,
            ScalarType.UInt32 => 4,
            _ => 0
        };

        private static float ReadCoord(byte[] buf, int off, ScalarType t) => t switch
        {
            ScalarType.Float64 => (float)BitConverter.ToDouble(buf, off),
            ScalarType.Float32 => BitConverter.ToSingle(buf, off),
            _ => 0f
        };

        private static byte ReadColorByte(byte[] buf, int off, ScalarType t) => t switch
        {
            ScalarType.UInt8 => buf[off],
            ScalarType.Float32 => (byte)Mathf.Clamp(Mathf.RoundToInt(BitConverter.ToSingle(buf, off) * 255f), 0, 255),
            _ => 255
        };

        private static int ReadInt(BinaryReader r, ScalarType t) => t switch
        {
            ScalarType.UInt8 => r.ReadByte(),
            ScalarType.Int32 => r.ReadInt32(),
            ScalarType.UInt32 => unchecked((int)r.ReadUInt32()),
            _ => 0
        };
    }
}
