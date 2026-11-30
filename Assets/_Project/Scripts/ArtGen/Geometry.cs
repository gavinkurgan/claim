using System;
using System.Collections.Generic;

namespace Vaultbreakers.ArtGen
{
    public struct V2 { public float X, Y; public V2(float x, float y) { X = x; Y = y; } }

    public struct V3
    {
        public float X, Y, Z;
        public V3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, float s) => new V3(a.X * s, a.Y * s, a.Z * s);
        public static float Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public float Length => (float)Math.Sqrt(X * X + Y * Y + Z * Z);
        public V3 Normalized { get { float l = Length; return l > 1e-6f ? this * (1f / l) : new V3(0, 1, 0); } }
        public static V3 Scale(V3 a, V3 s) => new V3(a.X * s.X, a.Y * s.Y, a.Z * s.Z);
    }

    /// <summary>
    /// Flat-shaded, palette-UV'd mesh data (engine-free). Submesh 0 = palette body; submesh 1 = "trim", a white region
    /// the game tints per renderer (seat colour on hunters, colour variant on familiars, purple on elites).
    /// Winding: Cross(b − a, c − a) points outward, which is front-facing in Unity.
    /// </summary>
    public sealed class MeshData
    {
        public readonly string Name;
        public readonly List<V3> Positions = new List<V3>();
        public readonly List<V3> Normals = new List<V3>();
        public readonly List<V2> UVs = new List<V2>();
        public readonly List<int>[] Submeshes = { new List<int>(), new List<int>() };
        /// <summary>Palette swatch per vertex (for previews / colour lookups without a texture).</summary>
        public readonly List<int> Swatches = new List<int>();

        public MeshData(string name) { Name = name; }

        public int TriangleCount => (Submeshes[0].Count + Submeshes[1].Count) / 3;

        public void AddTriangle(V3 a, V3 b, V3 c, int swatch, int submesh, V3 outwardHint)
        {
            V3 n = V3.Cross(b - a, c - a);
            V3 centre = (a + b + c) * (1f / 3f);
            if (V3.Dot(n, centre - outwardHint) < 0f) { V3 t = b; b = c; c = t; n = n * -1f; }
            n = n.Normalized;
            V2 uv = Palette.SwatchUV(swatch);
            int start = Positions.Count;
            foreach (V3 p in new[] { a, b, c })
            {
                Positions.Add(p); Normals.Add(n); UVs.Add(uv); Swatches.Add(swatch);
            }
            List<int> list = Submeshes[submesh];
            list.Add(start); list.Add(start + 1); list.Add(start + 2);
        }

        public (V3 min, V3 max) Bounds()
        {
            var min = new V3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new V3(float.MinValue, float.MinValue, float.MinValue);
            foreach (V3 p in Positions)
            {
                min = new V3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                max = new V3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
            }
            return (min, max);
        }
    }

    /// <summary>Builds low-poly models from primitives (boxes, prisms/cones, icospheres) with Euler rotations (degrees).</summary>
    public sealed class MeshBuilder
    {
        public readonly MeshData Data;
        public MeshBuilder(string name) { Data = new MeshData(name); }

        private static V3 Rotate(V3 p, V3 euler)
        {
            // Z, then X, then Y (Unity's order for Euler angles).
            double rx = euler.X * Math.PI / 180, ry = euler.Y * Math.PI / 180, rz = euler.Z * Math.PI / 180;
            float cz = (float)Math.Cos(rz), sz = (float)Math.Sin(rz);
            p = new V3(p.X * cz - p.Y * sz, p.X * sz + p.Y * cz, p.Z);
            float cx = (float)Math.Cos(rx), sx = (float)Math.Sin(rx);
            p = new V3(p.X, p.Y * cx - p.Z * sx, p.Y * sx + p.Z * cx);
            float cy = (float)Math.Cos(ry), sy = (float)Math.Sin(ry);
            return new V3(p.X * cy + p.Z * sy, p.Y, -p.X * sy + p.Z * cy);
        }

        private void Quad(V3 a, V3 b, V3 c, V3 d, int swatch, int sub, V3 centre)
        {
            Data.AddTriangle(a, b, c, swatch, sub, centre);
            Data.AddTriangle(a, c, d, swatch, sub, centre);
        }

        public MeshBuilder Box(V3 centre, V3 size, int swatch, int sub = 0, V3 euler = default)
        {
            var c = new V3[8];
            for (int i = 0; i < 8; i++)
            {
                var local = new V3(((i & 1) == 0 ? -0.5f : 0.5f) * size.X, ((i & 2) == 0 ? -0.5f : 0.5f) * size.Y, ((i & 4) == 0 ? -0.5f : 0.5f) * size.Z);
                c[i] = centre + Rotate(local, euler);
            }
            Quad(c[0], c[1], c[3], c[2], swatch, sub, centre); // -Z
            Quad(c[4], c[5], c[7], c[6], swatch, sub, centre); // +Z
            Quad(c[0], c[2], c[6], c[4], swatch, sub, centre); // -X
            Quad(c[1], c[3], c[7], c[5], swatch, sub, centre); // +X
            Quad(c[0], c[1], c[5], c[4], swatch, sub, centre); // -Y
            Quad(c[2], c[3], c[7], c[6], swatch, sub, centre); // +Y
            return this;
        }

        /// <summary>N-sided prism along local Y (topRadius 0 = cone). radius X/Z can differ for ovals.</summary>
        public MeshBuilder Prism(V3 centre, float radius, float height, int sides, int swatch, int sub = 0, V3 euler = default,
            float topRadius = -1f, float zScale = 1f)
        {
            if (topRadius < 0f) topRadius = radius;
            var bottom = new V3[sides]; var top = new V3[sides];
            for (int i = 0; i < sides; i++)
            {
                double a = 2 * Math.PI * i / sides;
                float x = (float)Math.Cos(a), z = (float)Math.Sin(a) * zScale;
                bottom[i] = centre + Rotate(new V3(x * radius, -height / 2, z * radius), euler);
                top[i] = centre + Rotate(new V3(x * topRadius, height / 2, z * topRadius), euler);
            }
            V3 bc = centre + Rotate(new V3(0, -height / 2, 0), euler), tc = centre + Rotate(new V3(0, height / 2, 0), euler);
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                if (topRadius > 1e-4f) Quad(bottom[i], bottom[j], top[j], top[i], swatch, sub, centre);
                else Data.AddTriangle(bottom[i], bottom[j], tc, swatch, sub, centre);
                Data.AddTriangle(bc, bottom[j], bottom[i], swatch, sub, centre);
                if (topRadius > 1e-4f) Data.AddTriangle(tc, top[i], top[j], swatch, sub, centre);
            }
            return this;
        }

        public MeshBuilder Cone(V3 centre, float radius, float height, int sides, int swatch, int sub = 0, V3 euler = default) =>
            Prism(centre, radius, height, sides, swatch, sub, euler, 0f);

        private static readonly V3[] Ico;
        private static readonly int[] IcoFaces =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
        };

        static MeshBuilder()
        {
            float t = (1f + (float)Math.Sqrt(5)) / 2f;
            Ico = new[]
            {
                new V3(-1, t, 0), new V3(1, t, 0), new V3(-1, -t, 0), new V3(1, -t, 0),
                new V3(0, -1, t), new V3(0, 1, t), new V3(0, -1, -t), new V3(0, 1, -t),
                new V3(t, 0, -1), new V3(t, 0, 1), new V3(-t, 0, -1), new V3(-t, 0, 1)
            };
            for (int i = 0; i < Ico.Length; i++) Ico[i] = Ico[i].Normalized;
        }

        /// <summary>Low-poly icosphere (20 faces; subdivide = 80 faces). scale gives ellipsoids.</summary>
        public MeshBuilder Sphere(V3 centre, V3 scale, int swatch, int sub = 0, bool subdivide = false, V3 euler = default)
        {
            for (int f = 0; f < IcoFaces.Length; f += 3)
            {
                V3 a = Ico[IcoFaces[f]], b = Ico[IcoFaces[f + 1]], c = Ico[IcoFaces[f + 2]];
                if (!subdivide) { Tri(a, b, c); continue; }
                V3 ab = ((a + b) * 0.5f).Normalized, bc = ((b + c) * 0.5f).Normalized, ca = ((c + a) * 0.5f).Normalized;
                Tri(a, ab, ca); Tri(ab, b, bc); Tri(ca, bc, c); Tri(ab, bc, ca);
            }
            return this;

            void Tri(V3 a, V3 b, V3 c) =>
                Data.AddTriangle(centre + Rotate(V3.Scale(a, scale), euler), centre + Rotate(V3.Scale(b, scale), euler),
                    centre + Rotate(V3.Scale(c, scale), euler), swatch, sub, centre);
        }

        public MeshBuilder Sphere(V3 centre, float radius, int swatch, int sub = 0, bool subdivide = false) =>
            Sphere(centre, new V3(radius, radius, radius), swatch, sub, subdivide);

        /// <summary>Ring of small boxes (halos, floating rings, bow arcs when partial).</summary>
        public MeshBuilder Ring(V3 centre, float radius, float thickness, int segments, int swatch, int sub = 0, V3 euler = default,
            float arcDegrees = 360f, float startDegrees = 0f)
        {
            int count = arcDegrees >= 360f ? segments : segments + 1;
            for (int i = 0; i < count; i++)
            {
                double a = (startDegrees + arcDegrees * i / segments) * Math.PI / 180;
                var local = new V3((float)Math.Cos(a) * radius, (float)Math.Sin(a) * radius, 0);
                float seg = (float)(2 * Math.PI * radius / segments) * 1.15f;
                var segEuler = new V3(0, 0, (float)(a * 180 / Math.PI) + 90);
                Box(centre + Rotate(local, euler), new V3(seg, thickness, thickness), swatch, sub, Combine(segEuler, euler));
            }
            return this;
        }

        // Approximation: Euler composition for ring segments (exact enough for placeholder art).
        private static V3 Combine(V3 inner, V3 outer) => new V3(inner.X + outer.X, inner.Y + outer.Y, inner.Z + outer.Z);
    }
}
