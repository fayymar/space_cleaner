using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Plasma cutter (M3, art pass A4), moved into a module by M13 without behaviour changes: hold on an attachment point
    /// (or on an attached part) to cut it. It keeps its role of precise dismantling and component salvage.
    /// </summary>
    public sealed class CutterTool : ToolModule
    {
        private LineRenderer _beam;
        private ParticleSystem _sparks;
        private float _sparkTimer;

        public override ToolKind Kind => ToolKind.Cutter;
        public override bool Working => IsCutting;
        public override bool Trying => IsCutting;
        public override SfxLoop Loop => IsCutting ? SfxLoop.Cutter : SfxLoop.None;

        public bool IsCutting { get; private set; }

        public override float HudGauge
        {
            get
            {
                var p = Ctl.AimedPoint;
                return IsCutting && p != null && Session != null ? (float)Session.GetCutProgress(p.WreckId, p.PointIndex) : -1f;
            }
        }

        public override void Tick(in PlayerInputFrame frame, float dt)
        {
            IsCutting = false;
            var point = Ctl.AimedPoint;
            if (!frame.PrimaryHeld || point == null)
            {
                return;
            }

            var outcome = Root.TickCut(point.WreckId, point.PointIndex, dt);
            IsCutting = outcome == CutOutcome.Cutting;
        }

        public override void Release(MagnetReleaseReason reason) => IsCutting = false;

        public override void UpdateEffects(Vector3 muzzle, float dt)
        {
            var art = ArtLibrary.Active;
            var fx = ArtFx.Instance;
            bool cutting = IsCutting && Session != null && Session.SelectedTool == ToolKind.Cutter;
            if (_beam == null && cutting)
            {
                bool artBeam = art != null && art.FxBeamCutter != null;
                _beam = EffectFactory.CreateBeam("CutterBeam", Ctl.transform, artBeam ? art.FxBeamCutter : Ctl.CutterBeamMaterial, artBeam ? 0.09f : 0.05f);
                if (artBeam)
                {
                    _beam.textureMode = LineTextureMode.Tile;
                    _beam.numCapVertices = 4;
                }

                _sparks = EffectFactory.CreateSparks("CutterSparks", Ctl.transform, Ctl.SparkMaterial, new Color(1f, 0.8f, 0.35f));
            }

            if (_beam == null)
            {
                return;
            }

            if (cutting && Ctl.AimedPoint != null)
            {
                Vector3 hit = Ctl.AimedPoint.transform.position;
                EffectFactory.SetBeam(_beam, muzzle, hit);
                float w = 0.07f + 0.03f * Mathf.PerlinNoise(Time.time * 25f, 0.3f); // plasma flicker (width only; no camera shake)
                _beam.startWidth = w;
                _beam.endWidth = w * 0.45f;
                _sparkTimer -= dt;
                if (_sparkTimer <= 0f)
                {
                    if (fx != null)
                    {
                        Vector3 away = (Head.position - hit).normalized;
                        fx.Sparks(hit, Vector3.Reflect(-away, Random.onUnitSphere) + away, 5, ArtFx.Amber, 5f);
                        fx.Flash(hit, ArtFx.Orange, Random.Range(0.35f, 0.55f), 0.06f);
                    }
                    else
                    {
                        EffectFactory.Burst(_sparks, hit, 6);
                    }

                    _sparkTimer = 0.04f;
                }
            }
            else
            {
                _beam.enabled = false;
            }
        }
    }
}
