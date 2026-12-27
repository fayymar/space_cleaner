using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>What a surface is, for the switchable graphics pass.</summary>
    public enum LookSurface
    {
        /// <summary>Ordinary junk of the field.</summary>
        Junk,

        /// <summary>Large junk (hull sections, engine blocks): also worn.</summary>
        LargeJunk,

        /// <summary>A rare find: never darkens with distance, its outline glows.</summary>
        Rare,

        /// <summary>The ship's hull: worn, sooty at the nozzles, lacquered.</summary>
        Hull,

        /// <summary>The storage container: worn and lacquered.</summary>
        Container,

        /// <summary>Hall pipes: a little frost.</summary>
        Pipes,

        /// <summary>Oxygen bottles: frost.</summary>
        Bottle,

        /// <summary>A lamp or a screen: keeps its own shader, only its glow is raised above the bloom threshold.</summary>
        Emitter,
    }

    /// <summary>
    /// Run-time copies of the approved materials with the SpaceCleaner/LookLit shader. The originals (maps, colours, assets) are
    /// never written; with the pass off every renderer gets its original materials back.
    /// </summary>
    public static class LookMaterials
    {
        public const string ShaderPath = "Look/LookLit";

        /// <summary>Emitters must reach at least this (linear) to glow over the raised bloom threshold.</summary>
        public const float EmitterLevel = 2.4f;

        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), BaseColor = Shader.PropertyToID("_BaseColor"),
            BumpMap = Shader.PropertyToID("_BumpMap"), MaskMap = Shader.PropertyToID("_MetallicGlossMap"), OcclusionMap = Shader.PropertyToID("_OcclusionMap"),
            EmissionMap = Shader.PropertyToID("_EmissionMap"), EmissionColor = Shader.PropertyToID("_EmissionColor"),
            DetailAlbedo = Shader.PropertyToID("_DetailAlbedoMap"), DetailNormal = Shader.PropertyToID("_DetailNormalMap"),
            WearTex = Shader.PropertyToID("_ScWearTex");

        private sealed class Entry
        {
            public Renderer Renderer;
            public Material[] Original;
            public LookSurface Surface;
        }

        private static readonly Dictionary<(Material, LookSurface), Material> Copies = new Dictionary<(Material, LookSurface), Material>();
        private static readonly List<Entry> Entries = new List<Entry>();
        private static readonly Vector4[] Soot = new Vector4[4];
        private static Shader _shader;
        private static Texture2D _wear;

        /// <summary>Do any of the running effects need the special materials on this surface?</summary>
        public static bool Wanted(LookSurface s)
        {
            const LookEffects lit = LookEffects.Bloom | LookEffects.Vacuum;
            switch (s)
            {
                case LookSurface.Junk: return LookSettings.IsOn(lit | LookEffects.Depth) || LookSettings.Live && LookSettings.AtlasGlow;
                case LookSurface.LargeJunk: return LookSettings.IsOn(lit | LookEffects.Depth | LookEffects.Wear) || LookSettings.Live && LookSettings.AtlasGlow;
                case LookSurface.Rare: return LookSettings.IsOn(lit);
                case LookSurface.Hull:
                case LookSurface.Container: return LookSettings.IsOn(lit | LookEffects.Wear | LookEffects.Lacquer);
                case LookSurface.Emitter: return LookSettings.IsOn(LookEffects.Bloom);
                default: return LookSettings.IsOn(LookEffects.Lacquer);
            }
        }

        /// <summary>The materials to draw a surface with right now: the originals, or their copies for the running effects.</summary>
        public static Material[] For(Material[] original, LookSurface surface)
        {
            if (original == null || !Wanted(surface))
            {
                return original;
            }

            var r = new Material[original.Length];
            for (int i = 0; i < r.Length; i++)
            {
                r[i] = Copy(original[i], surface);
            }

            return r;
        }

        /// <summary>A renderer that follows the switches from now on (its present materials are the originals).</summary>
        public static void Register(Renderer renderer, LookSurface surface)
        {
            if (renderer == null || Entries.Exists(x => x.Renderer == renderer))
            {
                return;
            }

            var e = new Entry { Renderer = renderer, Original = renderer.sharedMaterials, Surface = surface };
            Entries.Add(e);
            if (Wanted(surface))
            {
                renderer.sharedMaterials = For(e.Original, surface);
            }
        }

        public static void RegisterAll(GameObject go, LookSurface surface)
        {
            if (go == null)
            {
                return;
            }

            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                Register(r, surface);
            }
        }

        /// <summary>Points of the hull where the nozzles leave soot (the hull mesh's own space, w = radius there).</summary>
        public static void SetSoot(IReadOnlyList<Vector4> points)
        {
            for (int i = 0; i < Soot.Length; i++)
            {
                Soot[i] = i < points.Count ? points[i] : Vector4.zero;
            }

            Refresh();
        }

        /// <summary>Applies the switches to every copy and every registered renderer.</summary>
        public static void Refresh()
        {
            foreach (var kv in Copies)
            {
                Tune(kv.Value, kv.Key.Item1, kv.Key.Item2);
            }

            Entries.RemoveAll(e => e.Renderer == null);
            foreach (var e in Entries)
            {
                e.Renderer.sharedMaterials = For(e.Original, e.Surface);
            }
        }

        /// <summary>Gives every renderer its original materials back and destroys the copies.</summary>
        public static void Clear()
        {
            foreach (var e in Entries)
            {
                if (e.Renderer != null)
                {
                    e.Renderer.sharedMaterials = e.Original;
                }
            }

            Entries.Clear();
            foreach (var m in Copies.Values)
            {
                Destroy(m);
            }

            Copies.Clear();
            System.Array.Clear(Soot, 0, Soot.Length);
            Destroy(_wear);
            _wear = null;
        }

        private static void Destroy(Object o)
        {
            if (o == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(o);
            }
            else
            {
                Object.DestroyImmediate(o);
            }
        }

        /// <summary>Can the copy show everything this material shows? Glass, cut-outs and other shaders keep their own material.</summary>
        public static bool CanCopy(Material m) => m != null && m.shader != null && m.shader.name == RuntimeMaterials.LitShaderName
            && m.renderQueue < (int)UnityEngine.Rendering.RenderQueue.AlphaTest && !m.IsKeywordEnabled("_ALPHATEST_ON")
            && !m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") && !m.IsKeywordEnabled("_SPECULAR_SETUP") && !m.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");

        private static Material Copy(Material src, LookSurface surface)
        {
            if (!CanCopy(src))
            {
                return src;
            }

            if (Copies.TryGetValue((src, surface), out var m) && m != null)
            {
                return m;
            }

            if (surface == LookSurface.Emitter)
            {
                if (!src.IsKeywordEnabled("_EMISSION"))
                {
                    return src;
                }

                m = new Material(src) { name = src.name + "_Emitter" };
            }
            else
            {
                if (_shader == null)
                {
                    _shader = Resources.Load<Shader>(ShaderPath);
                }

                if (_shader == null || !_shader.isSupported)
                {
                    return src;
                }

                m = new Material(_shader) { name = src.name + "_Look", enableInstancing = true, hideFlags = HideFlags.DontSave };
                CopyMaps(src, m);
            }

            Copies[(src, surface)] = m;
            Tune(m, src, surface);
            return m;
        }

        private static void CopyMaps(Material src, Material m)
        {
            Tex(src, m, BaseMap, true);
            m.SetTextureScale(BaseMap, src.GetTextureScale(BaseMap));
            m.SetTextureOffset(BaseMap, src.GetTextureOffset(BaseMap));
            m.SetColor(BaseColor, src.GetColor(BaseColor));
            Tex(src, m, BumpMap, src.IsKeywordEnabled("_NORMALMAP"));
            m.SetFloat("_BumpScale", src.GetFloat("_BumpScale"));
            bool mask = src.IsKeywordEnabled("_METALLICSPECGLOSSMAP");
            Tex(src, m, MaskMap, mask);
            m.SetFloat("_HasMask", mask ? 1f : 0f);
            m.SetFloat("_Metallic", src.GetFloat("_Metallic"));
            m.SetFloat("_Smoothness", src.GetFloat("_Smoothness"));
            Tex(src, m, OcclusionMap, src.IsKeywordEnabled("_OCCLUSIONMAP"));
            m.SetFloat("_OcclusionStrength", src.GetFloat("_OcclusionStrength"));
            Tex(src, m, EmissionMap, true);
            m.SetFloat("_Cull", src.GetFloat("_Cull"));
            bool detail = src.IsKeywordEnabled("_DETAIL_MULX2") || src.IsKeywordEnabled("_DETAIL_SCALED");
            Tex(src, m, DetailAlbedo, detail);
            Tex(src, m, DetailNormal, detail);
            m.SetTextureScale(DetailAlbedo, src.GetTextureScale(DetailAlbedo));
            m.SetTextureOffset(DetailAlbedo, src.GetTextureOffset(DetailAlbedo));
            m.SetFloat("_DetailNormalMapScale", detail ? src.GetFloat("_DetailNormalMapScale") : 0f);
        }

        private static void Tex(Material src, Material dst, int id, bool used)
        {
            var t = used ? src.GetTexture(id) : null;
            if (t != null)
            {
                dst.SetTexture(id, t); // otherwise the shader's neutral default stays
            }
        }

        private static void Tune(Material m, Material src, LookSurface surface)
        {
            if (m == null || src == null)
            {
                return;
            }

            bool glows = src.IsKeywordEnabled("_EMISSION");
            Color emission = glows ? src.GetColor(EmissionColor) : Color.black;
            bool bloom = LookSettings.IsOn(LookEffects.Bloom);
            if (surface == LookSurface.Emitter)
            {
                m.SetColor(EmissionColor, Raise(emission, EmitterLevel));
                return;
            }

            if (surface == LookSurface.Rare)
            {
                bool map = src.GetTexture(EmissionMap) != null;
                m.SetColor(EmissionColor, bloom && map ? Raise(emission, EmitterLevel) : emission);
                // without a glow map the whole model would shine, so the outline carries the glow and the model stays readable
                m.SetColor("_RimGlow", bloom ? Raise(emission, map ? 0.8f : EmitterLevel) : Color.black);
            }
            else
            {
                bool atlas = LookSettings.AtlasGlow && !glows && src.GetTexture(EmissionMap) != null;
                m.SetColor(EmissionColor, atlas ? Color.white * EmitterLevel : emission);
            }

            bool outside = surface != LookSurface.Pipes && surface != LookSurface.Bottle;
            // shadow sides are nearly black, yet the player must still find the pieces there
            m.SetFloat("_Lift", !LookSettings.IsOn(LookEffects.Vacuum) ? 0f : surface == LookSurface.Rare ? 0.12f : surface == LookSurface.Junk || surface == LookSurface.LargeJunk ? 0.045f : 0f);
            m.SetFloat("_Contour", outside ? 1f : 0f);
            m.SetFloat("_Field", surface == LookSurface.Junk || surface == LookSurface.LargeJunk ? 1f : 0f);

            bool wear = LookSettings.IsOn(LookEffects.Wear);
            float amount = !wear ? 0f : surface == LookSurface.Hull || surface == LookSurface.Container || surface == LookSurface.LargeJunk ? 1f : 0f;
            m.SetFloat("_Wear", amount);
            m.SetVector("_WearFade", surface == LookSurface.Hull ? new Vector4(20f, 70f, 5.3f, 1.1f) : new Vector4(10f, 36f, 1.7f, 0.6f));
            for (int i = 0; i < Soot.Length; i++)
            {
                m.SetVector("_Soot" + i, surface == LookSurface.Hull ? Soot[i] : Vector4.zero);
            }

            bool lacquer = LookSettings.IsOn(LookEffects.Lacquer);
            bool coat = lacquer && (surface == LookSurface.Hull || surface == LookSurface.Container);
            m.SetFloat("_CoatMask", coat ? 0.5f : 0f);
            m.SetFloat("_CoatSmoothness", 0.85f);
            if (coat)
            {
                m.EnableKeyword("_CLEARCOAT");
            }
            else
            {
                m.DisableKeyword("_CLEARCOAT");
            }

            m.SetFloat("_Frost", !lacquer ? 0f : surface == LookSurface.Bottle ? 0.8f : surface == LookSurface.Pipes ? 0.55f : 0f);
            if (amount > 0f || lacquer)
            {
                if (_wear == null)
                {
                    _wear = BuildWear(256);
                }

                Shader.SetGlobalTexture(WearTex, _wear);
            }
        }

        /// <summary>The same hue, at least as bright as <paramref name="level"/> (never darker than it was).</summary>
        public static Color Raise(Color c, float level)
        {
            float m = c.maxColorComponent;
            return m <= 1e-4f || m >= level ? c : new Color(c.r * level / m, c.g * level / m, c.b * level / m, c.a);
        }

        // ------------------------------------------------------------------ wear texture

        /// <summary>
        /// A tileable set of masks made once at start: R = large soft patches, G = fine scratches, B = grain. The shader reads it in
        /// the object's metres at unrelated scales, so its repeat does not show.
        /// </summary>
        public static Texture2D BuildWear(int size)
        {
            var patches = new float[size * size];
            var scratches = new float[size * size];
            var rng = new System.Random(27122026);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f, amp = 0.5f;
                    for (int o = 0, cells = 4; o < 4; o++, cells *= 2, amp *= 0.5f)
                    {
                        sum += amp * TileNoise(x * cells / (float)size, y * cells / (float)size, cells, o);
                    }

                    patches[y * size + x] = Mathf.Clamp01((sum / 0.9375f - 0.5f) * 1.7f + 0.5f);
                }
            }

            for (int k = 0; k < 70; k++)
            {
                float x = (float)rng.NextDouble() * size, y = (float)rng.NextDouble() * size;
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, bend = ((float)rng.NextDouble() - 0.5f) * 0.012f;
                int len = 14 + rng.Next(size / 3);
                float strength = 0.35f + 0.65f * (float)rng.NextDouble();
                for (int i = 0; i < len; i++)
                {
                    float v = strength * Mathf.Sin(Mathf.PI * (i + 0.5f) / len); // thin ends
                    int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
                    float fx = x - xi, fy = y - yi;
                    Put(scratches, size, xi, yi, v * (1f - fx) * (1f - fy));
                    Put(scratches, size, xi + 1, yi, v * fx * (1f - fy));
                    Put(scratches, size, xi, yi + 1, v * (1f - fx) * fy);
                    Put(scratches, size, xi + 1, yi + 1, v * fx * fy);
                    x += Mathf.Cos(a);
                    y += Mathf.Sin(a);
                    a += bend;
                }
            }

            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                px[i] = new Color32((byte)(patches[i] * 255f), (byte)(Mathf.Clamp01(scratches[i]) * 255f), (byte)rng.Next(256), 255);
            }

            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "SC_LookWear", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave,
            };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        private static void Put(float[] a, int size, int x, int y, float v)
        {
            int i = (y % size + size) % size * size + (x % size + size) % size;
            a[i] = Mathf.Max(a[i], v);
        }

        private static float TileNoise(float x, float y, int cells, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float H(int a, int b)
            {
                unchecked
                {
                    uint h = (uint)((a % cells + cells) % cells * 374761393 + (b % cells + cells) % cells * 668265263 + seed * 69069 + 1);
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
                }
            }

            return Mathf.Lerp(Mathf.Lerp(H(xi, yi), H(xi + 1, yi), fx), Mathf.Lerp(H(xi, yi + 1), H(xi + 1, yi + 1), fx), fy);
        }
    }
}
