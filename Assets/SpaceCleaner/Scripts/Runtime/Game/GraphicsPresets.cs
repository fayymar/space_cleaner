using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A9: Low / Medium / High / Ultra graphics presets. Changes only rendering cost: render scale, MSAA,
    /// shadow distance, LOD bias, texture mip limit, post-processing and how far the instanced (non-interactive)
    /// far debris is drawn. The interactive near radius and every game rule stay the same.
    /// Works on a runtime copy of the URP asset, so the project asset is never modified (not even in the Editor).
    /// </summary>
    public sealed class GraphicsPresets : MonoBehaviour
    {
        private GameRoot _root;
        private UniversalRenderPipelineAsset _runtimeAsset;
        private RenderPipelineAsset _original;
        private GraphicsQuality _applied = (GraphicsQuality)(-1);

        public struct Preset
        {
            public float RenderScale;
            public int Msaa;
            public float ShadowDistance;
            public float LodBias;
            public int MipLimit;
            public bool Post;
            public float FarRadius;
            public int FarInstances;

            /// <summary>M14: interactive pieces, outer ring radius and its thinned instances.</summary>
            public int ActivePieces;
            public float OuterRadius;
            public int OuterInstances;
        }

        public static Preset For(GraphicsQuality q)
        {
            switch (q)
            {
                case GraphicsQuality.Low:
                    return new Preset { RenderScale = 0.8f, Msaa = 1, ShadowDistance = 30f, LodBias = 0.6f, MipLimit = 1, Post = false, FarRadius = 250f, FarInstances = 8000, ActivePieces = 600, OuterRadius = 700f, OuterInstances = 3000 };
                case GraphicsQuality.Medium:
                    return new Preset { RenderScale = 1f, Msaa = 1, ShadowDistance = 45f, LodBias = 0.8f, MipLimit = 0, Post = true, FarRadius = 320f, FarInstances = 15000, ActivePieces = 900, OuterRadius = 1000f, OuterInstances = 6000 };
                case GraphicsQuality.Ultra:
                    return new Preset { RenderScale = 1f, Msaa = 4, ShadowDistance = 90f, LodBias = 1.6f, MipLimit = 0, Post = true, FarRadius = 600f, FarInstances = 40000, ActivePieces = 2000, OuterRadius = 1800f, OuterInstances = 20000 };
                default:
                    return new Preset { RenderScale = 1f, Msaa = 2, ShadowDistance = 60f, LodBias = 1.1f, MipLimit = 0, Post = true, FarRadius = 400f, FarInstances = 22000, ActivePieces = 1200, OuterRadius = 1200f, OuterInstances = 8000 }; // M14: ~31k instances, the stable 60 FPS level measured on the target PC
            }
        }

        public void Bind(GameRoot root)
        {
            _root = root;
            GameSettings.Changed -= OnSettingsChanged;
            GameSettings.Changed += OnSettingsChanged;
            Apply(GameSettings.Graphics);
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= OnSettingsChanged;
            if (_runtimeAsset != null)
            {
                if (QualitySettings.renderPipeline == _runtimeAsset)
                {
                    QualitySettings.renderPipeline = _original;
                }

                Destroy(_runtimeAsset);
            }
        }

        private void OnSettingsChanged() => Apply(GameSettings.Graphics);

        /// <summary>
        /// Whether the preset wants post-processing (null = no preset applied yet). The first-person view model camera
        /// (an overlay on top of the player camera) runs it for the whole stack, so the hands are tone-mapped like the
        /// world; the base camera then renders without it.
        /// </summary>
        public static bool? PostWanted { get; private set; }

        public void Apply(GraphicsQuality q)
        {
            if (q == _applied)
            {
                return;
            }

            _applied = q;
            var p = For(q);
            var current = QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline;
            if (_runtimeAsset == null && current is UniversalRenderPipelineAsset urp)
            {
                _original = QualitySettings.renderPipeline;
                _runtimeAsset = Instantiate(urp);
                _runtimeAsset.name = urp.name + " (runtime)";
                _runtimeAsset.hideFlags = HideFlags.DontSave;
                QualitySettings.renderPipeline = _runtimeAsset;
            }

            if (_runtimeAsset != null)
            {
                _runtimeAsset.renderScale = p.RenderScale;
                _runtimeAsset.msaaSampleCount = p.Msaa;
                _runtimeAsset.shadowDistance = p.ShadowDistance;
            }

            if (!Application.isEditor)
            {
                // In the Editor these would leak into ProjectSettings/QualitySettings; players only.
                QualitySettings.lodBias = p.LodBias;
                QualitySettings.globalTextureMipmapLimit = p.MipLimit;
            }
            var cam = _root != null && _root.Player != null ? _root.Player.GetComponentInChildren<Camera>() : Camera.main;
            if (cam != null && ArtLibrary.Active != null)
            {
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = p.Post;
                PostWanted = p.Post;
            }

            if (_root != null && _root.Streamer != null)
            {
                _root.Streamer.SetFarDrawing(p.FarRadius, p.FarInstances);
                _root.Streamer.SetBudgets(p.ActivePieces, p.OuterRadius, p.OuterInstances);
            }
        }
    }
}
