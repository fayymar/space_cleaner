using System.Text;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// A6/A7 assets built from the factory textures: sky, Earth, atmosphere, sun glow and effect materials,
    /// and the URP volume profiles (global look + one grading profile per sector). Called from
    /// <see cref="ArtLibraryBuilder"/>. Existing assets are kept unless forced, so manual tuning survives.
    /// </summary>
    public static class ArtEnvironmentBuilder
    {
        public const string Env = ArtLibraryBuilder.ArtRoot + "/Textures/Environment/";
        public const string SettingsFolder = ArtLibraryBuilder.ArtRoot + "/Settings";

        public static void Build(ArtLibrary lib, bool force, StringBuilder sb)
        {
            PrototypeSceneGenerator.EnsureFolder(SettingsFolder);
            lib.UiFont = AssetDatabase.LoadAssetAtPath<Font>(ArtLibraryBuilder.ArtRoot + "/Fonts/Play-Regular.ttf");
            lib.UiFontBold = AssetDatabase.LoadAssetAtPath<Font>(ArtLibraryBuilder.ArtRoot + "/Fonts/Play-Bold.ttf");
            lib.Skybox = Mat("SC_Sky", "Skybox/Panoramic", force, sb, m =>
            {
                m.SetTexture("_MainTex", Tex("SC_Sky_Equirect.png"));
                m.SetFloat("_Mapping", 1f);
                m.SetFloat("_ImageType", 0f);
                m.SetFloat("_Exposure", 1.0f);
                m.SetFloat("_Rotation", 0f);
                m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 1f));
            });
            lib.Earth = Mat("SC_Earth", "SpaceCleaner/Earth", force, sb, m =>
            {
                m.SetTexture("_DayTex", Tex("SC_Earth_Day.png"));
                m.SetTexture("_NightTex", Tex("SC_Earth_Night.png"));
                m.SetTexture("_CloudTex", Tex("SC_Earth_Clouds.png"));
            });
            lib.Atmosphere = Mat("SC_Atmosphere", "SpaceCleaner/Atmosphere", force, sb, m =>
            {
                m.SetColor("_Color", new Color(0.30f, 0.58f, 1f));
                m.SetColor("_Sunset", new Color(1f, 0.45f, 0.18f));
                m.SetFloat("_Power", 5f);
                m.SetFloat("_Intensity", 1f);
                m.SetFloat("_PlanetRadius", 1f / 1.035f); // EnvironmentArt scales the shell to 1.035 x the Earth
                m.SetFloat("_Haze", 0.12f);
            });
            lib.SunGlow = Fx("SC_SunGlow", "SC_FX_Sun.png", new Color(1f, 0.88f, 0.7f), 7f, force, sb);
            lib.FxGlow = Fx("SC_FX_Glow", "SC_FX_Glow.png", Color.white, 2.5f, force, sb);
            lib.FxBeamMagnet = Fx("SC_FX_BeamMagnet", "SC_FX_Beam.png", new Color(0.25f, 0.85f, 0.95f), 2.2f, force, sb, new Vector4(-1.6f, 0f, 0f, 0f));
            lib.FxBeamCutter = Fx("SC_FX_BeamCutter", "SC_FX_Beam.png", new Color(1f, 0.55f, 0.2f), 3.5f, force, sb, new Vector4(-4f, 0f, 0f, 0f));
            lib.FxSpark = Fx("SC_FX_Spark", "SC_FX_Streak.png", new Color(1f, 0.75f, 0.35f), 4f, force, sb);
            lib.FxRing = Fx("SC_FX_Ring", "SC_FX_Ring.png", new Color(0.3f, 0.9f, 1f), 2f, force, sb);
            lib.FxPuff = Fx("SC_FX_Puff", "SC_FX_Puff.png", new Color(0.6f, 0.75f, 0.9f), 0.6f, force, sb);

            // A12: debris visibility system (instanced overlays, never applied to the debris materials themselves)
            lib.HighlightRim = Mat("SC_HighlightRim", "SpaceCleaner/HighlightRim", force, sb, m =>
            {
                m.SetFloat("_Power", 2.4f);
                m.SetFloat("_Core", 0.06f);
            });
            lib.HighlightHalo = Mat("SC_HighlightHalo", "SpaceCleaner/HighlightHalo", force, sb, m =>
            {
                m.SetFloat("_Core", 0.12f);
                m.SetFloat("_Falloff", 2.2f);
            });
            // A12: hatch status lenses — the additive FX shader with the soft glow sprite, tinted per state at runtime
            lib.HatchLens = Fx("SC_HatchLens", "SC_FX_Glow.png", Color.white, 3f, force, sb);
            EnsureHighlightConfig(sb);

            // M12: scanner pulse (shell + surface sweep) and holograms (strategic table, lab indicators)
            lib.ScanPulse = Mat("SC_ScanPulse", "SpaceCleaner/ScanPulse", force, sb, m =>
            {
                m.SetColor("_Color", new Color(0.22f, 0.87f, 0.92f, 1f));
                m.SetFloat("_Width", 2.5f);
            });
            lib.Hologram = Mat("SC_Hologram", "SpaceCleaner/Hologram", force, sb, m =>
            {
                m.SetColor("_Color", new Color(0.22f, 0.87f, 0.92f, 1f));
                m.SetFloat("_Body", 0.25f);
                m.SetFloat("_Rim", 0.9f);
                m.SetFloat("_Cull", 0f); // rings and panels are flat: both sides
            });
            lib.HologramEarth = Mat("SC_HologramEarth", "SpaceCleaner/Hologram", force, sb, m =>
            {
                m.SetColor("_Color", new Color(0.22f, 0.87f, 0.92f, 1f));
                m.SetTexture("_MainTex", Tex("SC_Earth_Day.png"));
                m.SetFloat("_TexStrength", 0.85f);
                m.SetFloat("_Body", 0.32f);
                m.SetFloat("_Rim", 1.1f);
                m.SetFloat("_Lines", 26f);
            });

            lib.PostProfile = Profile("SC_Post_Global", force, sb, p =>
            {
                var bloom = Add<Bloom>(p);
                bloom.threshold.Override(0.9f);
                bloom.intensity.Override(0.75f);
                bloom.scatter.Override(0.7f);
                bloom.tint.Override(new Color(1f, 0.95f, 0.9f));
                bloom.highQualityFiltering.Override(true);
                var tone = Add<Tonemapping>(p);
                tone.mode.Override(TonemappingMode.ACES);
                var ca = Add<ColorAdjustments>(p);
                ca.postExposure.Override(0.3f);
                ca.contrast.Override(18f);
                ca.saturation.Override(14f);
                var vig = Add<Vignette>(p);
                vig.intensity.Override(0.24f);
                vig.smoothness.Override(0.45f);
                var smh = Add<ShadowsMidtonesHighlights>(p);
                smh.shadows.Override(new Vector4(0.88f, 0.94f, 1.12f, 0f));   // cold, deep space shadows
                smh.highlights.Override(new Vector4(1.05f, 1.0f, 0.95f, 0f)); // warm sunlit highlights
                var lgg = Add<LiftGammaGain>(p);
                lgg.lift.Override(new Vector4(0.97f, 0.99f, 1.04f, -0.02f));   // slightly crushed, blue-black
            });

            // A11: warm, cosy interiors (blended in by ArtLighting while the camera is inside a vessel).
            lib.InteriorProfile = Profile("SC_Post_Interior", force, sb, p =>
            {
                var wb = Add<WhiteBalance>(p);
                wb.temperature.Override(14f);
                wb.tint.Override(3f);
                var ca = Add<ColorAdjustments>(p);
                ca.postExposure.Override(0.1f);
                ca.contrast.Override(6f);
                ca.saturation.Override(6f);
                var vig = Add<Vignette>(p);
                vig.intensity.Override(0.3f);
                vig.color.Override(new Color(0.12f, 0.06f, 0.02f));
                var bloom = Add<Bloom>(p);
                bloom.intensity.Override(0.9f);
                bloom.threshold.Override(0.85f);
            });

            // Sector characters: 0 landing zone (clean, blue), 1 rocket graveyard (warm, smoky), 2 satellite belt (cold, crisp)
            var tints = new[] { new Color(1f, 1f, 1f), new Color(1f, 0.86f, 0.72f), new Color(0.82f, 0.9f, 1.05f) };
            var exposure = new[] { 0f, -0.1f, -0.2f };
            var saturation = new[] { 0f, -8f, -12f };
            var contrast = new[] { 0f, 8f, 12f };
            lib.SectorProfiles = new VolumeProfile[3];
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                lib.SectorProfiles[i] = Profile("SC_Post_Sector" + i, force, sb, p =>
                {
                    var ca = Add<ColorAdjustments>(p);
                    ca.colorFilter.Override(tints[k]);
                    ca.postExposure.Override(exposure[k]);
                    ca.saturation.Override(saturation[k]);
                    ca.contrast.Override(contrast[k]);
                });
            }
        }

        /// <summary>A12: Resources/SpaceCleanerHighlight.asset with the default tuning; an existing asset is kept (manual tuning survives).</summary>
        private static void EnsureHighlightConfig(StringBuilder sb)
        {
            const string path = "Assets/SpaceCleaner/Resources/" + DebrisHighlightConfig.ResourcePath + ".asset";
            if (AssetDatabase.LoadAssetAtPath<DebrisHighlightConfig>(path) != null)
            {
                return;
            }

            PrototypeSceneGenerator.EnsureFolder("Assets/SpaceCleaner/Resources");
            var cfg = ScriptableObject.CreateInstance<DebrisHighlightConfig>();
            AssetDatabase.CreateAsset(cfg, path);
            sb.AppendLine("  + " + path);
        }

        private static Texture2D Tex(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Env + file);

        private static Material Mat(string name, string shaderName, bool force, StringBuilder sb, System.Action<Material> setup)
        {
            string path = ArtLibraryBuilder.MaterialsFolder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null && !force)
            {
                return mat;
            }

            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                sb.AppendLine("  WARNING: shader " + shaderName + " not found for " + name);
                return mat;
            }

            bool create = mat == null;
            if (create)
            {
                mat = new Material(shader) { name = name };
            }
            else
            {
                mat.shader = shader;
            }

            mat.enableInstancing = true;
            setup?.Invoke(mat);
            if (create)
            {
                AssetDatabase.CreateAsset(mat, path);
            }

            EditorUtility.SetDirty(mat);
            sb.AppendLine((create ? "  + " : "  ~ ") + path);
            return mat;
        }

        private static Material Fx(string name, string tex, Color tint, float intensity, bool force, StringBuilder sb, Vector4 scroll = default)
        {
            return Mat(name, "SpaceCleaner/AdditiveFX", force, sb, m =>
            {
                m.SetTexture("_MainTex", Tex(tex));
                m.SetColor("_TintColor", tint);
                m.SetFloat("_Intensity", intensity);
                m.SetVector("_Scroll", scroll);
            });
        }

        private static VolumeProfile Profile(string name, bool force, StringBuilder sb, System.Action<VolumeProfile> setup)
        {
            string path = SettingsFolder + "/" + name + ".asset";
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (p != null && !force)
            {
                return p;
            }

            if (p != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
            setup(p);
            foreach (var c in p.components)
            {
                c.name = c.GetType().Name;
                AssetDatabase.AddObjectToAsset(c, p);
            }

            EditorUtility.SetDirty(p);
            sb.AppendLine("  + " + path);
            return p;
        }

        private static T Add<T>(VolumeProfile p) where T : VolumeComponent => p.Add<T>(true);
    }
}
