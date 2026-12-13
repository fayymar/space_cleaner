using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A11: skinned EVA glove (Art/Models/Rigged/Gear_Hand*.fbx, rig documented in Tools/AssetFactory/HANDS.md)
    /// driven by code — no Animator, no clips. Each finger joint is rotated about its flex axis (hand-root space,
    /// positive = curl) on top of the rest pose; poses are blended every frame (open, magnet grip, cutter grip,
    /// fist) plus a trigger squeeze. Purely visual.
    /// </summary>
    public sealed class EvaHandRig
    {
        public enum Pose { Open, MagnetGrip, CutterGrip, Fist }

        private static readonly string[] Fingers = { "thumb", "index", "middle", "ring", "pinky" };

        // Flex axes of the RIGHT hand in hand-root space (HANDS.md); left hand = (x, -y, -z).
        private static readonly Vector3[] FlexAxisRight =
        {
            new Vector3(0.431f, -0.601f, 0.673f),
            new Vector3(0f, -0.996f, 0.087f),
            new Vector3(0f, -1f, 0.017f),
            new Vector3(0f, -0.999f, -0.052f),
            new Vector3(0f, -0.990f, -0.139f),
        };

        // [pose][finger][joint] flex degrees (HANDS.md pose table).
        private static readonly float[][][] Poses =
        {
            new[] { new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f } },
            new[] { new[] { 6f, 6f, 34f }, new[] { 9f, 84f, 48f }, new[] { 79f, 24f, 60f }, new[] { 73f, 24f, 50f }, new[] { 61f, 8f, 35f } },
            new[] { new[] { 2f, 4f, 22f }, new[] { 18f, 75f, 66f }, new[] { 81f, 26f, 62f }, new[] { 75f, 26f, 52f }, new[] { 63f, 10f, 37f } },
            new[] { new[] { 10f, 24f, 46f }, new[] { 88f, 100f, 62f }, new[] { 90f, 102f, 62f }, new[] { 90f, 102f, 62f }, new[] { 90f, 98f, 60f } },
        };

        public Transform Root { get; private set; }
        public Transform Forearm { get; private set; }
        public SkinnedMeshRenderer Renderer { get; private set; }

        private readonly Transform[,] _bones = new Transform[5, 3];
        private readonly Quaternion[,] _rest = new Quaternion[5, 3];
        private readonly Vector3[,] _axis = new Vector3[5, 3];
        private Quaternion _forearmRest;
        private readonly float[,] _current = new float[5, 3];

        public static EvaHandRig Create(GameObject prefab, Transform parent, bool right, ArtLibrary art)
        {
            if (prefab == null)
            {
                return null;
            }

            var go = Object.Instantiate(prefab, parent, false);
            go.name = right ? "EvaHandRight" : "EvaHandLeft";
            SetLayer(go.transform, parent.gameObject.layer);
            var rig = new EvaHandRig { Root = go.transform };
            string side = right ? "_R" : "_L";
            var hand = FindDeep(go.transform, "hand" + side);
            rig.Forearm = FindDeep(go.transform, "forearm" + side);
            if (hand == null)
            {
                Object.Destroy(go);
                return null;
            }

            rig._forearmRest = rig.Forearm != null ? rig.Forearm.localRotation : Quaternion.identity;
            for (int f = 0; f < 5; f++)
            {
                Vector3 a = FlexAxisRight[f];
                if (!right)
                {
                    a = new Vector3(a.x, -a.y, -a.z);
                }

                Vector3 worldAxis = go.transform.TransformDirection(a.normalized); // axes are in prefab-root space
                for (int j = 0; j < 3; j++)
                {
                    var b = FindDeep(go.transform, Fingers[f] + "_0" + (j + 1) + side);
                    rig._bones[f, j] = b;
                    if (b != null)
                    {
                        rig._rest[f, j] = b.localRotation;
                        rig._axis[f, j] = Quaternion.Inverse(b.parent.rotation) * worldAxis;
                    }
                }
            }

            rig.Renderer = go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (rig.Renderer != null)
            {
                rig.Renderer.sharedMaterials = new[] { art.Atlas };
                rig.Renderer.shadowCastingMode = ShadowCastingMode.Off;
                rig.Renderer.receiveShadows = false;
                rig.Renderer.lightProbeUsage = LightProbeUsage.Off;
                rig.Renderer.updateWhenOffscreen = true;
                rig.Renderer.skinnedMotionVectors = false;
            }

            return rig;
        }

        /// <summary>Blend between two poses (t 0..1), then add a trigger squeeze on the index (degrees) and a global curl.</summary>
        public void Apply(Pose a, Pose b, float t, float trigger, float extraCurl, float sharpness)
        {
            var pa = Poses[(int)a];
            var pb = Poses[(int)b];
            for (int f = 0; f < 5; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    float target = Mathf.Lerp(pa[f][j], pb[f][j], t) + extraCurl * (f == 0 ? 0.4f : 1f);
                    if (f == 1)
                    {
                        target += trigger * (j == 0 ? 0.6f : j == 1 ? 1f : 0.5f);
                    }

                    _current[f, j] = sharpness <= 0f ? target : Mathf.Lerp(_current[f, j], target, sharpness);
                    var bone = _bones[f, j];
                    if (bone != null)
                    {
                        bone.localRotation = Quaternion.AngleAxis(_current[f, j], _axis[f, j]) * _rest[f, j];
                    }
                }
            }
        }

        /// <summary>Points the sleeve (forearm bone, rest = −Z of the hand root) along a world direction.</summary>
        public void AimSleeve(Vector3 worldDir)
        {
            if (Forearm == null)
            {
                return;
            }

            Forearm.localRotation = _forearmRest;
            Vector3 rest = Root.TransformDirection(Vector3.back);
            Forearm.rotation = Quaternion.FromToRotation(rest, worldDir.normalized) * Forearm.rotation;
        }

        public void SetVisible(bool on)
        {
            if (Root != null && Root.gameObject.activeSelf != on)
            {
                Root.gameObject.SetActive(on);
            }
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name)
            {
                return t;
            }

            foreach (Transform c in t)
            {
                var r = FindDeep(c, name);
                if (r != null)
                {
                    return r;
                }
            }

            return null;
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform c in t)
            {
                SetLayer(c, layer);
            }
        }
    }
}
