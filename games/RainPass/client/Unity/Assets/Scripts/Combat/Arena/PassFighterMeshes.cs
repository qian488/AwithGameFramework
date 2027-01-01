using System;
using UnityEngine;

namespace Test.Client.Combat
{
    /// <summary>
    /// Procedural sculpted samurai/ronin geometry primitives (conical woven kasa hat,
    /// curved katana blade, tapered haori cloak, domed sode pauldron, crescent kabuto horns)
    /// so Rain Pass fighters have sharp Sekiro/Ghost-of-Tsushima silhouettes instead of raw cubes.
    /// </summary>
    internal static class PassFighterMeshes
    {
        private static Mesh conicalKasa;
        private static Mesh curvedKatana;
        private static Mesh taperedCloak;
        private static Mesh curvedPauldron;
        private static Mesh flameCone;
        private static Mesh cedarBough;
        private static Mesh jaggedCrag;

        internal static Mesh ConicalKasa => Ensure(ref conicalKasa, BuildConicalKasa);
        internal static Mesh CurvedKatana => Ensure(ref curvedKatana, BuildCurvedKatana);
        internal static Mesh TaperedCloak => Ensure(ref taperedCloak, BuildTaperedCloak);
        internal static Mesh CurvedPauldron => Ensure(ref curvedPauldron, BuildCurvedPauldron);
        internal static Mesh FlameCone => Ensure(ref flameCone, BuildFlameCone);
        internal static Mesh CedarBough => Ensure(ref cedarBough, BuildCedarBough);
        internal static Mesh JaggedCrag => Ensure(ref jaggedCrag, BuildJaggedCrag);

        private static Mesh Ensure(ref Mesh slot, Func<Mesh> factory)
        {
            if (slot != null) return slot;
            slot = factory();
            slot.hideFlags = HideFlags.HideAndDontSave;
            return slot;
        }

        private static Mesh BuildConicalKasa()
        {
            const int segs = 24;
            const int rings = 4; // apex -> mid slope -> outer rim -> inner lip
            var mesh = new Mesh { name = "Procedural Conical Kasa" };
            int vertCount = 1 + rings * segs;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            verts[0] = new Vector3(0f, 0.28f, 0f);
            uvs[0] = new Vector2(0.5f, 0.5f);

            float[] radii = { 0.24f, 0.46f, 0.62f, 0.55f };
            float[] heights = { 0.17f, 0.06f, -0.02f, -0.045f };

            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    float ang = s * Mathf.PI * 2f / segs;
                    int idx = 1 + r * segs + s;
                    float c = Mathf.Cos(ang);
                    float sn = Mathf.Sin(ang);
                    verts[idx] = new Vector3(c * radii[r], heights[r], sn * radii[r]);
                    uvs[idx] = new Vector2(0.5f + c * radii[r], 0.5f + sn * radii[r]);
                }
            }

            var tris = new int[segs * 3 + (rings - 1) * segs * 6];
            int t = 0;
            // Apex fan
            for (int s = 0; s < segs; s++)
            {
                int next = (s + 1) % segs;
                tris[t++] = 0;
                tris[t++] = 1 + next;
                tris[t++] = 1 + s;
            }
            // Ring strips
            for (int r = 0; r < rings - 1; r++)
            {
                int r0 = 1 + r * segs;
                int r1 = 1 + (r + 1) * segs;
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    tris[t++] = r0 + s;
                    tris[t++] = r0 + next;
                    tris[t++] = r1 + next;
                    tris[t++] = r0 + s;
                    tris[t++] = r1 + next;
                    tris[t++] = r1 + s;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildCurvedKatana()
        {
            // Unit-length curved katana along +Z (0 -> 1), subtle sori upward curve (+Y) & sharp kissaki tip
            const int slices = 8;
            var mesh = new Mesh { name = "Procedural Curved Katana" };
            var verts = new Vector3[(slices + 1) * 4];
            var uvs = new Vector2[verts.Length];
            for (int i = 0; i <= slices; i++)
            {
                float u = (float)i / slices;
                float z = u;
                float curveY = u * u * 0.065f;
                float halfW = Mathf.Lerp(0.036f, 0.008f, Mathf.Pow(u, 1.8f));
                float thick = Mathf.Lerp(0.014f, 0.003f, u);
                int b = i * 4;
                verts[b + 0] = new Vector3(0f, curveY + thick, z);           // spine top
                verts[b + 1] = new Vector3(halfW, curveY, z);                // cutting edge right
                verts[b + 2] = new Vector3(0f, curveY - thick, z);           // spine bottom
                verts[b + 3] = new Vector3(-halfW * 0.65f, curveY, z);       // mune back
                for (int k = 0; k < 4; k++) uvs[b + k] = new Vector2(k * 0.25f, u);
            }

            var tris = new int[slices * 4 * 6];
            int t = 0;
            for (int i = 0; i < slices; i++)
            {
                int a = i * 4;
                int b = (i + 1) * 4;
                for (int k = 0; k < 4; k++)
                {
                    int kn = (k + 1) % 4;
                    tris[t++] = a + k;
                    tris[t++] = b + k;
                    tris[t++] = b + kn;
                    tris[t++] = a + k;
                    tris[t++] = b + kn;
                    tris[t++] = a + kn;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildTaperedCloak()
        {
            // Flowing curved mantle/haori tail behind shoulders
            const int rows = 5;
            const int cols = 5;
            var mesh = new Mesh { name = "Procedural Tapered Cloak" };
            var verts = new Vector3[rows * cols * 2];
            var uvs = new Vector2[verts.Length];
            int half = rows * cols;
            for (int r = 0; r < rows; r++)
            {
                float v = (float)r / (rows - 1);
                float width = Mathf.Lerp(0.32f, 0.44f, v);
                float y = Mathf.Lerp(0.0f, -0.78f, v);
                float z = -0.04f - v * 0.22f - Mathf.Sin(v * Mathf.PI) * 0.05f;
                for (int c = 0; c < cols; c++)
                {
                    float u = (float)c / (cols - 1) - 0.5f;
                    float x = u * 2f * width;
                    float archZ = z + (0.25f - u * u) * 0.16f;
                    int idx = r * cols + c;
                    verts[idx] = new Vector3(x, y, archZ);
                    verts[half + idx] = new Vector3(x, y, archZ + 0.024f);
                    uvs[idx] = uvs[half + idx] = new Vector2(u + 0.5f, v);
                }
            }

            var tris = new int[(rows - 1) * (cols - 1) * 12];
            int t = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                for (int c = 0; c < cols - 1; c++)
                {
                    int i0 = r * cols + c;
                    int i1 = i0 + 1;
                    int i2 = i0 + cols;
                    int i3 = i2 + 1;
                    // Back face
                    tris[t++] = i0; tris[t++] = i2; tris[t++] = i3;
                    tris[t++] = i0; tris[t++] = i3; tris[t++] = i1;
                    // Front face
                    tris[t++] = half + i0; tris[t++] = half + i3; tris[t++] = half + i2;
                    tris[t++] = half + i0; tris[t++] = half + i1; tris[t++] = half + i3;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildCurvedPauldron()
        {
            // Domed samurai sode shoulder plate with clean outward-facing normals (no doubled-face normal cancellation!)
            const int rows = 5;
            const int cols = 7;
            var mesh = new Mesh { name = "Procedural Sode Pauldron" };
            var verts = new Vector3[rows * cols];
            var uvs = new Vector2[verts.Length];
            for (int r = 0; r < rows; r++)
            {
                float v = (float)r / (rows - 1);
                float phi = Mathf.Lerp(0.18f, 1.25f, v);
                for (int c = 0; c < cols; c++)
                {
                    float u = (float)c / (cols - 1);
                    float theta = Mathf.Lerp(-1.15f, 1.15f, u);
                    float radius = 0.23f;
                    verts[r * cols + c] = new Vector3(
                        Mathf.Sin(phi) * Mathf.Cos(theta) * radius,
                        Mathf.Cos(phi) * radius * 0.85f - 0.08f,
                        Mathf.Sin(phi) * Mathf.Sin(theta) * radius * 1.05f);
                    uvs[r * cols + c] = new Vector2(u, v);
                }
            }

            var tris = new int[(rows - 1) * (cols - 1) * 6];
            int t = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                for (int c = 0; c < cols - 1; c++)
                {
                    int i0 = r * cols + c;
                    int i1 = i0 + 1;
                    int i2 = i0 + cols;
                    int i3 = i2 + 1;
                    tris[t++] = i0; tris[t++] = i2; tris[t++] = i3;
                    tris[t++] = i0; tris[t++] = i3; tris[t++] = i1;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildCedarBough()
        {
            // Sculpted flared evergreen cedar canopy tier (jagged organic rim, no glossy bubble!)
            const int segs = 14;
            var mesh = new Mesh { name = "Procedural Cedar Bough" };
            var verts = new Vector3[segs * 2 + 2];
            var uvs = new Vector2[verts.Length];
            verts[0] = new Vector3(0f, 0.72f, 0f);
            uvs[0] = new Vector2(0.5f, 1f);
            for (int s = 0; s < segs; s++)
            {
                float ang = s * Mathf.PI * 2f / segs;
                float jag = (s % 2 == 0) ? 1.0f : 0.76f;
                float midR = 0.56f * (0.92f + 0.08f * jag);
                float botR = 1.0f * jag;
                verts[1 + s] = new Vector3(Mathf.Cos(ang) * midR, 0.30f, Mathf.Sin(ang) * midR);
                verts[1 + segs + s] = new Vector3(Mathf.Cos(ang) * botR, -0.18f - (s % 2) * 0.08f, Mathf.Sin(ang) * botR);
                uvs[1 + s] = new Vector2((float)s / segs, 0.5f);
                uvs[1 + segs + s] = new Vector2((float)s / segs, 0f);
            }
            verts[segs * 2 + 1] = new Vector3(0f, -0.15f, 0f);
            uvs[segs * 2 + 1] = new Vector2(0.5f, 0f);

            var tris = new int[segs * 12];
            int t = 0;
            for (int s = 0; s < segs; s++)
            {
                int n = (s + 1) % segs;
                int m0 = 1 + s, m1 = 1 + n;
                int b0 = 1 + segs + s, b1 = 1 + segs + n;
                tris[t++] = 0; tris[t++] = m1; tris[t++] = m0;
                tris[t++] = m0; tris[t++] = m1; tris[t++] = b1;
                tris[t++] = m0; tris[t++] = b1; tris[t++] = b0;
                tris[t++] = segs * 2 + 1; tris[t++] = b0; tris[t++] = b1;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildJaggedCrag()
        {
            // Sharp sumi-e angular mountain crag silhouette (replaces glossy spherical domes!)
            const int segs = 10;
            var mesh = new Mesh { name = "Procedural Mountain Crag" };
            var verts = new Vector3[segs * 2 + 2];
            var uvs = new Vector2[verts.Length];
            verts[0] = new Vector3(0.08f, 1.0f, -0.05f);
            uvs[0] = new Vector2(0.5f, 1f);
            for (int s = 0; s < segs; s++)
            {
                float ang = s * Mathf.PI * 2f / segs;
                float ridge = 0.72f + 0.34f * Mathf.Abs(Mathf.Sin(ang * 2.5f + 0.7f));
                float midY = 0.42f + 0.14f * Mathf.Cos(ang * 3f);
                verts[1 + s] = new Vector3(Mathf.Cos(ang) * 0.56f * ridge, midY, Mathf.Sin(ang) * 0.54f * ridge);
                verts[1 + segs + s] = new Vector3(Mathf.Cos(ang) * 1.0f * ridge, 0f, Mathf.Sin(ang) * 0.96f * ridge);
                uvs[1 + s] = new Vector2((float)s / segs, 0.5f);
                uvs[1 + segs + s] = new Vector2((float)s / segs, 0f);
            }
            verts[segs * 2 + 1] = Vector3.zero;
            uvs[segs * 2 + 1] = new Vector2(0.5f, 0f);

            var tris = new int[segs * 9];
            int t = 0;
            for (int s = 0; s < segs; s++)
            {
                int n = (s + 1) % segs;
                int m0 = 1 + s, m1 = 1 + n;
                int b0 = 1 + segs + s, b1 = 1 + segs + n;
                tris[t++] = 0; tris[t++] = m1; tris[t++] = m0;
                tris[t++] = m0; tris[t++] = m1; tris[t++] = b1;
                tris[t++] = m0; tris[t++] = b1; tris[t++] = b0;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildFlameCone()
        {
            const int segs = 12;
            var mesh = new Mesh { name = "Procedural Flame Cone" };
            var verts = new Vector3[segs + 2];
            var uvs = new Vector2[verts.Length];
            verts[0] = new Vector3(0f, 1f, 0f); // flame tip
            uvs[0] = new Vector2(0.5f, 1f);
            for (int s = 0; s < segs; s++)
            {
                float ang = s * Mathf.PI * 2f / segs;
                float r = 0.28f + 0.05f * Mathf.Sin(ang * 3f);
                verts[1 + s] = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                uvs[1 + s] = new Vector2((float)s / segs, 0f);
            }
            verts[segs + 1] = Vector3.zero;
            uvs[segs + 1] = new Vector2(0.5f, 0f);

            var tris = new int[segs * 6];
            int t = 0;
            for (int s = 0; s < segs; s++)
            {
                int next = (s + 1) % segs;
                tris[t++] = 0; tris[t++] = 1 + next; tris[t++] = 1 + s;
                tris[t++] = segs + 1; tris[t++] = 1 + s; tris[t++] = 1 + next;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
