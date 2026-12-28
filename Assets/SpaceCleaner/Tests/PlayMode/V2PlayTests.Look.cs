using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>The switchable graphics pass: switches parse, "off" is exactly the earlier picture's setup, nothing outlives the world.</summary>
    public sealed partial class V2PlayTests
    {
        [Test]
        public void Look_CommandLineTextParses()
        {
            Assert.IsTrue(LookSettings.TryParse("off", out var e));
            Assert.AreEqual(LookEffects.None, e);
            Assert.IsTrue(LookSettings.TryParse("all", out e));
            Assert.AreEqual(LookEffects.All, e);
            Assert.IsTrue(LookSettings.TryParse("1, 4,6", out e));
            Assert.AreEqual(LookEffects.Bloom | LookEffects.Vacuum | LookEffects.Earth, e);
            Assert.IsFalse(LookSettings.TryParse("9", out e));
            Assert.IsFalse(LookSettings.TryParse("1,x", out e));
            Assert.AreEqual(LookEffects.None, e);
            Assert.IsTrue(LookSettings.TryParseHall("50", out float b));
            Assert.AreEqual(0.5f, b, 1e-4f);
            Assert.IsFalse(LookSettings.TryParseHall("-5", out b));
            Assert.AreEqual(0.25f, LookSettings.NextHallLevel(0f), 1e-4f);
            Assert.AreEqual(0f, LookSettings.NextHallLevel(0.5f), 1e-4f);
        }

        [Test]
        public void Look_ShadersLoadAndCompile()
        {
            foreach (string path in new[] { LookMaterials.ShaderPath, "Look/LampCone", "V2/V2FarProxy" })
            {
                var s = Resources.Load<Shader>(path);
                Assert.IsNotNull(s, path);
#if UNITY_EDITOR
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(s), path);
#endif
            }
        }

        private static string LookState()
        {
            var sun = RenderSettings.sun;
            var parts = new List<string>
            {
                sun.shadows.ToString(), sun.shadowStrength.ToString("0.000"), RenderSettings.ambientSkyColor.ToString("0.0000"),
                RenderSettings.ambientEquatorColor.ToString("0.0000"), RenderSettings.ambientGroundColor.ToString("0.0000"),
            };
            foreach (string global in new[] { "_ScDepth", "_ScSunCap", "_ScFlash", "_ScVacuum", "_ScRare", "_ScEarth" })
            {
                parts.Add(global + Shader.GetGlobalVector(global));
            }

            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            {
                if (l.name.StartsWith("Hall"))
                {
                    parts.Add(l.name + l.intensity.ToString("0.000"));
                }
            }

            return string.Join("|", parts);
        }

        [Test]
        public void Look_PlanetFacesOutwardOnlyWithEffectSix()
        {
            foreach (bool outward in new[] { false, true })
            {
                var mesh = EnvironmentArt.SphereMesh(16, 8, outward);
                var v = mesh.vertices;
                var t = mesh.triangles;
                int middle = 16 * 4 * 6; // a triangle at the equator, not a degenerate one at a pole
                var a = v[t[middle]];
                var face = Vector3.Cross(v[t[middle + 1]] - a, v[t[middle + 2]] - a);
                Assert.AreEqual(outward, Vector3.Dot(face, a) > 0f);
                Object.DestroyImmediate(mesh);
            }
        }

        [UnityTest]
        public IEnumerator Look_OffRestoresEverythingAndOnUsesCopies()
        {
            var before = LookSettings.Effects;
            LookSettings.Effects = LookEffects.None;
            yield return Build();
            try
            {
                Assert.IsTrue(LookSettings.Live);
                string off = LookState();
                var originals = new Dictionary<Renderer, Material[]>();
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    foreach (var m in r.sharedMaterials)
                    {
                        Assert.IsFalse(m != null && m.shader.name == "SpaceCleaner/LookLit", r.name);
                    }

                    originals[r] = r.sharedMaterials;
                }

                LookSettings.Effects = LookEffects.All;
                yield return null;
                Assert.AreEqual(LightShadows.Hard, RenderSettings.sun.shadows);
                Assert.AreNotEqual(off, LookState());

                LookSettings.Effects = LookEffects.None;
                yield return null;
                Assert.AreEqual(off, LookState());
                foreach (var kv in originals)
                {
                    if (kv.Key != null && kv.Key.GetComponent<V2PieceTag>() == null)
                    {
                        CollectionAssert.AreEqual(kv.Value, kv.Key.sharedMaterials, kv.Key.name);
                    }
                }

                LookSettings.Effects = LookEffects.All;
                yield return null;
                Destroy();
                yield return null;
                Assert.IsFalse(LookSettings.Live);
                Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_ScDepth"));
            }
            finally
            {
                LookSettings.Effects = before;
            }
        }

        [UnityTest]
        public IEnumerator Look_SkyModeHidesStarsAndComesBack()
        {
            int before = LookSettings.SkyMode;
            LookSettings.SkyMode = 0;
            yield return Build();
            try
            {
                var env = Object.FindFirstObjectByType<EnvironmentArt>();
                Assert.IsNotNull(env);
                var flags = env.Camera.clearFlags;
                var background = env.Camera.backgroundColor;
                LookSettings.SkyMode = 1;
                Assert.AreEqual(CameraClearFlags.SolidColor, env.Camera.clearFlags);
                Assert.AreEqual(Color.black, env.Camera.backgroundColor);
                LookSettings.SkyMode = 0;
                Assert.AreEqual(flags, env.Camera.clearFlags);
                Assert.AreEqual(background, env.Camera.backgroundColor);
            }
            finally
            {
                LookSettings.SkyMode = before;
            }
        }

        [UnityTest]
        public IEnumerator Look_TheSunStaysOutOfTheHall()
        {
            yield return Build();
            foreach (string part in new[] { "Ceiling", "BackPillarLeft", "BackPillarRight", "BackAboveCorridor" })
            {
                var box = GameObject.Find(PrototypeWorldBuilder.RootName + "/MotherShip/Hall/" + part);
                Assert.IsNotNull(box, part);
                var r = box.GetComponent<Renderer>();
                Assert.IsTrue(r.enabled, part);
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, r.shadowCastingMode, part);
            }

            yield return null;
            var sun = RenderSettings.sun.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            Assert.AreEqual(ArtLighting.ExteriorLayer, (uint)sun.renderingLayers);
        }

        [UnityTest]
        public IEnumerator Look_OnlyLargePiecesCastShadows()
        {
            var before = LookSettings.Effects;
            LookSettings.Effects = LookEffects.Vacuum;
            yield return Build();
            try
            {
                Place(V2Space.FieldOrigin + new Vector3(0f, 0f, -60f), V2Space.FieldOrigin + new Vector3(0f, 0f, -90f));
                yield return Until(() => _root.FieldView.ActiveNearCount > 100, 10f, "near pieces");
                foreach (var t in Object.FindObjectsByType<V2PieceTag>(FindObjectsSortMode.None))
                {
                    bool casts = t.GetComponent<MeshRenderer>().shadowCastingMode != ShadowCastingMode.Off;
                    Assert.AreEqual(_root.RadiusOf(t.Piece) >= V2FieldView.ShadowRadius, casts, "piece " + t.Piece);
                }
            }
            finally
            {
                LookSettings.Effects = before;
            }
        }

        [UnityTest]
        public IEnumerator Look_ManyDeliveriesMakeOneFlashThatFades()
        {
            var before = LookSettings.Effects;
            LookSettings.Effects = LookEffects.Recycler;
            yield return Build();
            try
            {
                var f = _root.Furnace;
                yield return null;
                f.Flash(30);
                float peak = f.FlashLevel, lowest = peak;
                float end = Time.time + 0.6f;
                while (Time.time < end)
                {
                    f.Flash(1);
                    lowest = Mathf.Min(lowest, f.FlashLevel);
                    Assert.LessOrEqual(f.FlashLevel, peak + 1e-3f);
                    yield return null;
                }

                Assert.Greater(lowest, peak * 0.4f, "the flash must not blink while deliveries continue");
                yield return new WaitForSeconds(V2FurnaceIntake.FadeSeconds + 0.4f);
                Assert.AreEqual(0f, f.FlashLevel, 1e-3f);
            }
            finally
            {
                LookSettings.Effects = before;
            }
        }
    }
}
