using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Vaultbreakers.ArtGen;

namespace Vaultbreakers.EditorTools
{
    /// <summary>
    /// "Vaultbreakers → Generate Placeholder Art": turns ArtGen (engine-free C#) output into Unity assets:
    ///  - every 2D asset as a PNG (palette, card frames/back, type/status/skill/class/loot icons, familiar colour chips)
    ///    with import settings (palette: point-filtered, uncompressed; icons/cards: sprites)
    ///  - every model as a Mesh asset (flat-shaded, palette UVs, 2 submeshes) + prefab with [Palette, Trim] materials
    /// Output: Assets/_Project/Art/Generated/{Textures,Meshes,Prefabs,Materials}. Re-runnable; overwrites.
    /// The same ArtGen code renders previews outside Unity (Tools.ArtPreview), so what you see in docs is what you get.
    /// </summary>
    public static class PlaceholderArtGenerator
    {
        public const string Root = "Assets/_Project/Art/Generated";
        public const string TextureRoot = Root + "/Textures";
        public const string MeshRoot = Root + "/Meshes";
        public const string PrefabRoot = Root + "/Prefabs";
        public const string MaterialRoot = Root + "/Materials";

        [MenuItem("Vaultbreakers/Generate Placeholder Art")]
        public static void GenerateFromMenu()
        {
            int models = Generate();
            Debug.Log($"Placeholder art generated: {models} models + textures under {Root}");
        }

        public static int Generate()
        {
            foreach (string f in new[] { TextureRoot, MeshRoot, PrefabRoot, MaterialRoot }) ContentAssetGenerator.EnsureFolder(f);

            // ---- textures
            var written = new List<string>();
            foreach ((string path, ArtGen.Image image) in PlaceholderTextures.All())
            {
                string full = $"{TextureRoot}/{path}";
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, image.EncodePng());
                written.Add(full);
            }
            AssetDatabase.Refresh();
            foreach (string full in written)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(full);
                if (ti == null) continue;
                bool palette = full.EndsWith("palette.png");
                ti.textureType = palette ? TextureImporterType.Default : TextureImporterType.Sprite;
                ti.alphaIsTransparency = !palette;
                ti.mipmapEnabled = false;
                ti.filterMode = palette ? FilterMode.Point : FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }

            // ---- materials: palette (body) + white trim (tinted per renderer at runtime)
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            Shader lit = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
            var paletteTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureRoot}/Palette/palette.png");
            Material paletteMat = SaveMaterial("Palette", lit, Color.white, paletteTex);
            Material trimMat = SaveMaterial("Trim", lit, Color.white, null);

            // ---- meshes + prefabs
            int count = 0;
            foreach (string id in PlaceholderModels.All())
            {
                MeshData data = PlaceholderModels.Build(id);
                Mesh mesh = ToMesh(data);
                string meshPath = $"{MeshRoot}/{id}.asset";
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);

                var go = new GameObject(id);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { paletteMat, trimMat };
                if (id.StartsWith("tile_")) go.isStatic = true;
                PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabRoot}/{id}.prefab");
                Object.DestroyImmediate(go);
                count++;
            }
            AssetDatabase.SaveAssets();
            return count;
        }

        public static GameObject Prefab(string id) => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/{id}.prefab");
        public static Sprite Sprite(string relativePath) => AssetDatabase.LoadAssetAtPath<Sprite>($"{TextureRoot}/{relativePath}");

        private static Material SaveMaterial(string name, Shader shader, Color color, Texture2D tex)
        {
            string path = $"{MaterialRoot}/{name}.mat";
            AssetDatabase.DeleteAsset(path);
            var m = new Material(shader) { color = color, enableInstancing = true };
            if (tex != null)
            {
                m.mainTexture = tex;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.1f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Mesh ToMesh(MeshData d)
        {
            var mesh = new Mesh { name = d.Name };
            var v = new Vector3[d.Positions.Count];
            var n = new Vector3[d.Positions.Count];
            var uv = new Vector2[d.Positions.Count];
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = new Vector3(d.Positions[i].X, d.Positions[i].Y, d.Positions[i].Z);
                n[i] = new Vector3(d.Normals[i].X, d.Normals[i].Y, d.Normals[i].Z);
                uv[i] = new Vector2(d.UVs[i].X, d.UVs[i].Y);
            }
            mesh.vertices = v;
            mesh.normals = n;
            mesh.uv = uv;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(d.Submeshes[0], 0);
            mesh.SetTriangles(d.Submeshes[1], 1);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
