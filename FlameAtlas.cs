using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FraggnAUT.Torches
{
    public sealed partial class FlameRenderSystem
    {
        const int Frames = 32, W = 64, H = 112, Gutter = 2, AtlasCols = 8, AtlasRows = 4;
        const int AtlasW = AtlasCols * (W + 2 * Gutter), AtlasH = AtlasRows * (H + 2 * Gutter);
        readonly Frame[] frames = new Frame[Frames];
        readonly Frame[] lowFrames = new Frame[Frames];
        const int PaletteSide = FlamePalette.Side;
        readonly FlamePalette palette = new FlamePalette();
        readonly Color32[] tint = new Color32[256];
        Color32[] originalPixels, scratchPixels;
        Texture2D atlas, uploadTile;
        public int PaletteColors => palette.Count;
        public int PaletteUpdates { get; private set; }

        void UpdatePalette()
        {
            palette.Resolve();
            if (palette.Dirty.Count == 0) return;
            foreach (int slot in palette.Dirty)
            {
                uint c = palette[slot];
                float r = (c >> 16) / 255f, g = ((c >> 8) & 255) / 255f, b = (c & 255) / 255f;
                // The original tint formula depends only on the source green channel.
                for (int i = 0; i < tint.Length; i++)
                {
                    float core = Mathf.Clamp01((i / 255f - .19f) / .75f) * .38f;
                    tint[i] = new Color(Mathf.Lerp(r, 1, core), Mathf.Lerp(g, 1, core), Mathf.Lerp(b, 1, core), 1);
                }
                for (int j = 0; j < originalPixels.Length; j++)
                {
                    Color32 src = originalPixels[j];
                    Color32 pixel = tint[src.g];
                    pixel.a = src.a;
                    scratchPixels[j] = pixel;
                }

                int x = (slot % PaletteSide) * AtlasW, y = (slot / PaletteSide) * AtlasH;
                if (uploadTile != null)
                {
                    uploadTile.SetPixels32(scratchPixels);
                    uploadTile.Apply(false, false);
                    Graphics.CopyTexture(uploadTile, 0, 0, 0, 0, AtlasW, AtlasH, atlas, 0, 0, x, y);
                }
                else
                    atlas.SetPixels32(x, y, AtlasW, AtlasH, scratchPixels);
            }

            // Do not call Apply on the destination of a GPU copy.
            if (uploadTile == null) atlas.Apply(false, false);
            PaletteUpdates++;
        }

        sealed class Frame
        {
            public Vector3[] V;
            public Vector2[] UV;
            public int[] T;
        }

        static float Step(float lo, float hi, float x)
        {
            float u = Mathf.Clamp01((x - lo) / (hi - lo));
            return u * u * (3 - 2 * u);
        }

        void Init()
        {
            attempted = true;
            var shader = Shader.Find("HDRP/Unlit");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("HDRP/Unlit unavailable");
            material = new Material(shader)
            {
                name = "FraggnAUT torch shared flame",
                renderQueue = (int)RenderQueue.Transparent
            };
            HDMaterial.SetSurfaceType(material, true);
            material.SetFloat("_BlendMode", 0);
            material.SetColor("_UnlitColor", new Color(2.4f, 2.4f, 2.4f, 1));
            if (material.HasProperty("_AlphaCutoffEnable"))
                material.SetFloat("_AlphaCutoffEnable", 0);
            if (material.HasProperty("_DoubleSidedEnable"))
                material.SetFloat("_DoubleSidedEnable", 1);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0);
            HDMaterial.ValidateMaterial(material);
            atlas = new Texture2D(AtlasW * PaletteSide, AtlasH * PaletteSide, TextureFormat.RGBA32, false, false)
            {
                name = "Torches 32-frame atlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[AtlasW * AtlasH];
            for (int i = 0; i < Frames; i++)
            {
                frames[i] = MakeFrame(i, pixels);
                lowFrames[i] = MakeLowFrame(frames[i]);
            }

            originalPixels = pixels;
            scratchPixels = new Color32[pixels.Length];
            atlas.SetPixels32(0, 0, AtlasW, AtlasH, pixels);
            // Keep a CPU copy only on platforms that need the full-upload fallback.
            bool copyTiles = (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0;
            atlas.Apply(false, copyTiles);
            if (copyTiles)
                uploadTile = new Texture2D(AtlasW, AtlasH, TextureFormat.RGBA32, false, false)
                    { name = "Torches palette staging tile" };
            material.SetTexture("_UnlitColorMap", atlas);
            mesh = new Mesh
            {
                name = "FraggnAUT batched torch flames"
            };
            mesh.MarkDynamic();
            initialized = true;
            Mod.Log.Info("Atlas and 32 nonempty silhouettes created; one mesh and material, max=" + Limit + " detailed=" + DetailLimit);
        }

        Frame MakeFrame(int n, Color32[] atlasPixels)
        {
            var a = new Color32[W * H];
            float ph = n * 2 * Mathf.PI / Frames;
            int ox = (n % AtlasCols) * (W + 2 * Gutter) + Gutter, oy = (n / AtlasCols) * (H + 2 * Gutter) + Gutter;
            float height = .83f + .09f * Mathf.Sin(ph) + .025f * Mathf.Sin(3 * ph);
            for (int y = 0; y < H; y++)
            {
                float v = (y + .5f) / H;
                float center = (.105f * Mathf.Sin(ph + v * 5) + .055f * Mathf.Sin(2 * ph - v * 9)) * v * v;
                float q = v / height;
                float envelope = .72f * Mathf.Pow(Mathf.Max(0, 1 - q), .8f) * Step(0, 1, q * 8);
                float wobble = 1 + .13f * Mathf.Sin(2 * ph + q * 12) + .07f * Mathf.Sin(3 * ph - q * 19);
                for (int x = 0; x < W; x++)
                {
                    float u = 2 * (x + .5f) / W - 1;
                    float z = Mathf.Abs(u - center) / Mathf.Max(.001f, envelope * wobble);
                    float alpha = (1 - Step(.58f, 1, z)) * Step(0, 1, v * 18) * (1 - Step(.94f, 1, q));
                    float core = (1 - Step(.05f, .77f, z)) * Mathf.Clamp01(1 - q * .90f);
                    // Subtle internal filaments, without additional silhouette vertices.
                    float detail = .045f * Mathf.Sin(u * 19f + q * 14f - ph * 2f) * Mathf.Sin(q * 24f + ph);
                    core = Mathf.Clamp01(core + detail * Mathf.Sin(Mathf.PI * Mathf.Clamp01(q)));
                    Color c = Color.Lerp(new Color(1f, .19f, .018f, 1), new Color(1f, .94f, .60f, 1), core);
                    a[y * W + x] = new Color(c.r, c.g, c.b, alpha);
                    atlasPixels[(oy + y) * AtlasW + ox + x] = a[y * W + x];
                }
            }

            var vtx = new List<Vector3>(72);
            var uv = new List<Vector2>(72);
            var indices = new List<int>(216);
            for (int row = 0; row < 36; row++)
            {
                int y = Mathf.RoundToInt(row * (H - 1) / 35f);
                int lo = W, hi = -1;
                for (int x = 0; x < W; x++)
                {
                    if (a[y * W + x].a >= 36)
                    {
                        lo = Math.Min(lo, x);
                        hi = Math.Max(hi, x);
                    }
                }

                if (hi < lo)
                    continue;
                float v = (y + .5f) / H, l = (lo + .5f) / W, r = (hi + .5f) / W;
                if (r - l < .012f)
                {
                    l -= .006f;
                    r += .006f;
                }

                int k = vtx.Count;
                vtx.Add(new Vector3(l - .5f, v, 0));
                vtx.Add(new Vector3(r - .5f, v, 0));
                uv.Add(new Vector2((ox + l * W) / AtlasW, (oy + v * H) / AtlasH));
                uv.Add(new Vector2((ox + r * W) / AtlasW, (oy + v * H) / AtlasH));
                if (k > 0)
                    indices.AddRange(new[] { k - 2, k, k - 1, k - 1, k, k + 1 });
            }

            if (vtx.Count < 6 || indices.Count < 6 || vtx.Count > 72)
                throw new InvalidOperationException("Empty flame frame " + n);
            return new Frame
            {
                V = vtx.ToArray(),
                UV = uv.ToArray(),
                T = indices.ToArray()
            };
        }

        // Preserve the contour using six cross-sections; sample original atlas UVs. Maximum twelve vertices, ten triangles.
        Frame MakeLowFrame(Frame source)
        {
            int rows = source.V.Length / 2;
            const int sections = 6;
            var v = new Vector3[sections * 2];
            var uv = new Vector2[sections * 2];
            var t = new int[(sections - 1) * 6];
            for (int i = 0; i < sections; i++)
            {
                int j = (int)Math.Round((rows - 1) * i / (double)(sections - 1)) * 2;
                v[i * 2] = source.V[j];
                v[i * 2 + 1] = source.V[j + 1];
                uv[i * 2] = source.UV[j];
                uv[i * 2 + 1] = source.UV[j + 1];
                if (i > 0)
                {
                    int k = i * 2, b = (i - 1) * 6;
                    t[b] = k - 2;
                    t[b + 1] = k;
                    t[b + 2] = k - 1;
                    t[b + 3] = k - 1;
                    t[b + 4] = k;
                    t[b + 5] = k + 1;
                }
            }

            return new Frame
            {
                V = v,
                UV = uv,
                T = t
            };
        }
    }
}
