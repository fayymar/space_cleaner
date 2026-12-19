using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// AI review 87c9ff8, P1: stage modules (capsule / ship stages II–IV) installed after a hull that hides from inside
    /// must follow the same culling, otherwise a module shows through the cabin or the hall.
    /// </summary>
    public class StageArtCullingTests
    {
        [Test]
        public void StageRenderers_JoinTheHullCulling()
        {
            var vessel = new GameObject("Vessel");
            try
            {
                var hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hull.transform.SetParent(vessel.transform, false);
                var culling = ExteriorCulling.Attach(vessel.transform, hull, new[] { new Bounds(Vector3.zero, Vector3.one * 2f) });
                Assert.AreEqual(1, culling.RendererCount);

                var stage = new GameObject("StageKit");
                stage.transform.SetParent(vessel.transform, false);
                for (int i = 0; i < 3; i++)
                {
                    GameObject.CreatePrimitive(PrimitiveType.Sphere).transform.SetParent(stage.transform, false);
                }

                ArtDressing.RegisterWithCulling(vessel.transform, stage);
                Assert.AreEqual(4, culling.RendererCount, "hull + 3 stage renderers");
                ArtDressing.RegisterWithCulling(vessel.transform, stage);
                Assert.AreEqual(4, culling.RendererCount, "registering twice adds nothing");
            }
            finally
            {
                Object.DestroyImmediate(vessel);
            }
        }

        [Test]
        public void WithoutCulling_RegisterIsANoOp()
        {
            var vessel = new GameObject("Vessel");
            try
            {
                var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stage.transform.SetParent(vessel.transform, false);
                ArtDressing.RegisterWithCulling(vessel.transform, stage);
                Assert.IsNull(vessel.GetComponent<ExteriorCulling>(), "a hull fitted around the interior needs no culling");
                Assert.AreEqual(ShadowCastingMode.On, stage.GetComponent<Renderer>().shadowCastingMode);
            }
            finally
            {
                Object.DestroyImmediate(vessel);
            }
        }
    }
}
