using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A11: skinned first-person hand (Art/Models/Rigged: RoboHand*.fbx, before 02.01.2027 Gear_Hand*.fbx; rig contract in Tools/AssetFactory/HANDS.md)
    /// driven by code — no Animator, no clips. Each finger joint is rotated about its flex axis (hand-root space,
    /// positive = curl) on top of the rest pose; poses are blended every frame (open, magnet grip, cutter grip,
    /// fist, relaxed, reach, hold, point, handle) plus a trigger squeeze; thumb_01 also gets a per-pose opposition
    /// twist. Purely visual.
    /// </summary>
    public sealed class EvaHandRig
    {
        public enum Pose { Open, MagnetGrip, CutterGrip, Fist, Relaxed, Reach, Hold, Point, Handle }

        private static readonly string[] Fingers = { "thumb", "index", "middle", "ring", "pinky" };

        // Flex axes of the RIGHT hand in hand-root space (HANDS.md); left hand = (x, -y, -z).
        private static readonly Vector3[] FlexAxisRight =
        {
            new Vector3(0.645f, -0.464f, 0.607f),
            new Vector3(0f, -0.995f, 0.105f),
            new Vector3(0f, -1.000f, 0.026f),
            new Vector3(0f, -0.998f, -0.061f),
            new Vector3(0f, -0.988f, -0.156f),
        };

        // [pose][finger][joint] flex degrees (HANDS.md pose table), order = Pose enum.
        private static readonly float[][][] Poses =
        {
            new[] { new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f } },               // Open
            new[] { new[] { 30f, 10f, 4f }, new[] { 24f, 54f, 38f }, new[] { 68f, 47f, 34f }, new[] { 66f, 46f, 33f }, new[] { 57f, 40f, 28f } },   // MagnetGrip
            new[] { new[] { 26f, 8f, 4f }, new[] { 31f, 52f, 85f }, new[] { 69f, 48f, 34f }, new[] { 66f, 46f, 33f }, new[] { 57f, 40f, 28f } },    // CutterGrip
            new[] { new[] { 28f, 34f, 34f }, new[] { 86f, 100f, 58f }, new[] { 88f, 102f, 58f }, new[] { 88f, 102f, 58f }, new[] { 88f, 98f, 56f } }, // Fist
            new[] { new[] { 14f, 8f, 8f }, new[] { 12f, 18f, 10f }, new[] { 15f, 21f, 11f }, new[] { 18f, 24f, 12f }, new[] { 21f, 26f, 13f } },   // Relaxed (V2.4.3: one soft arc, each finger a little more bent than the previous one)
            new[] { new[] { 36f, 6f, 8f }, new[] { -6f, 2f, 2f }, new[] { -4f, 3f, 2f }, new[] { -2f, 4f, 3f }, new[] { 0f, 5f, 3f } },             // Reach
            new[] { new[] { 30f, 4f, 4f }, new[] { 32f, 22f, 45f }, new[] { 12f, 40f, 28f }, new[] { 4f, 38f, 27f }, new[] { 14f, 9f, 30f } },      // Hold
            new[] { new[] { 26f, 30f, 26f }, new[] { 2f, 4f, 2f }, new[] { 84f, 100f, 56f }, new[] { 86f, 100f, 56f }, new[] { 86f, 96f, 54f } },   // Point
            new[] { new[] { 34f, 24f, 22f }, new[] { 63f, 55f, 39f }, new[] { 74f, 51f, 47f }, new[] { 72f, 50f, 36f }, new[] { 58f, 41f, 29f } }, // Handle
        };

        // Thumb opposition: extra twist of thumb_01 about its own bone axis (degrees, per pose, order = Pose enum),
        // applied before the flex in Apply(). Axis in RIGHT hand-root space; left hand = (x, -y, -z) like the flex axes.
        private static readonly Vector3 ThumbTwistAxisRight = new Vector3(0.358f, -0.518f, -0.777f);
        private static readonly float[] ThumbTwist = { 0f, 10f, 6f, 26f, 12f, 30f, 34f, 24f, 22f };

        public Transform Root { get; private set; }
        public Transform Forearm { get; private set; }
        public SkinnedMeshRenderer Renderer { get; private set; }

        private readonly Transform[,] _bones = new Transform[5, 3];
        private readonly Quaternion[,] _rest = new Quaternion[5, 3];
        private readonly Vector3[,] _axis = new Vector3[5, 3];
        private Vector3 _twistAxis;   // thumb_01 opposition twist axis in its parent space (rest pose)
        private float _twist;
        private Quaternion _forearmRest;
        private readonly float[,] _current = new float[5, 3];

        /// <summary>The Sci-Fi Robo Hand (owner's choice of 02.01.2027; Tools/ExternalAssets/ea_robohand.py), not the V1 suit glove.</summary>
        public bool IsRobo { get; private set; }

        /// <summary>Files of the Robo Hand start with this.</summary>
        public const string RoboPrefix = "RoboHand";

        // the same numbers for the Robo Hand, measured on its joints (printed by ea_robohand.py)
        private static readonly Vector3[] RoboFlexAxisRight =
        {
            new Vector3(0.753f, -0.551f, 0.359f),
            new Vector3(0.000f, -0.999f, -0.039f),
            new Vector3(0.000f, -0.998f, -0.064f),
            new Vector3(0.000f, -0.992f, -0.130f),
            new Vector3(0.000f, -0.981f, -0.196f),
        };

        private static readonly Vector3 RoboThumbTwistAxisRight = new Vector3(0.276f, -0.230f, -0.933f);

        // its fingers are modelled a little bent already: half of the glove's relaxed pose gives the same soft arc
        private static readonly float[][] RoboRelaxed =
            { new[] { 10f, 6f, 6f }, new[] { 3f, 9f, 6f }, new[] { 5f, 11f, 7f }, new[] { 7f, 13f, 8f }, new[] { 9f, 15f, 9f } };

        private float[][] PoseOf(Pose p) => IsRobo && p == Pose.Relaxed ? RoboRelaxed : Poses[(int)p];

        public static EvaHandRig Create(GameObject prefab, Transform parent, bool right, ArtLibrary art)
        {
            if (prefab == null)
            {
                return null;
            }

            bool robo = prefab.name.StartsWith(RoboPrefix, System.StringComparison.Ordinal);
            var flexAxes = robo ? RoboFlexAxisRight : FlexAxisRight;
            var twistAxis = robo ? RoboThumbTwistAxisRight : ThumbTwistAxisRight;

            var go = Object.Instantiate(prefab, parent, false);
            go.name = right ? "EvaHandRight" : "EvaHandLeft";
            SetLayer(go.transform, parent.gameObject.layer);
            var rig = new EvaHandRig { Root = go.transform, IsRobo = robo };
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
                Vector3 a = flexAxes[f];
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

            var thumb = rig._bones[0, 0];
            if (thumb != null)
            {
                Vector3 t = twistAxis;
                if (!right)
                {
                    t = new Vector3(t.x, -t.y, -t.z);
                }

                rig._twistAxis = Quaternion.Inverse(thumb.parent.rotation) * go.transform.TransformDirection(t.normalized);
            }

            rig.Renderer = go.GetComponentInChildren<SkinnedMeshRenderer>();
            if (rig.Renderer != null)
            {
                rig.Renderer.sharedMaterials = new[] { art != null && art.HandMaterial != null ? art.HandMaterial : art?.Atlas }; // A12: own baked PBR set
                rig.Renderer.shadowCastingMode = ShadowCastingMode.Off;
                rig.Renderer.receiveShadows = false;
                rig.Renderer.lightProbeUsage = LightProbeUsage.Off;
                rig.Renderer.updateWhenOffscreen = true;
                rig.Renderer.skinnedMotionVectors = false;
                rig.Renderer.renderingLayerMask = ArtLighting.ExteriorLayer | ArtLighting.InteriorLayer; // lit by the sun and by cabin lights
            }

            return rig;
        }

        /// <summary>Blend between two poses (t 0..1), then add a trigger squeeze on the index (degrees) and a global curl.</summary>
        public void Apply(Pose a, Pose b, float t, float trigger, float extraCurl, float sharpness)
        {
            var pa = PoseOf(a);
            var pb = PoseOf(b);
            float twist = Mathf.Lerp(ThumbTwist[(int)a], ThumbTwist[(int)b], t);
            _twist = sharpness <= 0f ? twist : Mathf.Lerp(_twist, twist, sharpness);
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
                        var q = Quaternion.AngleAxis(_current[f, j], _axis[f, j]);
                        if (f == 0 && j == 0)
                        {
                            q *= Quaternion.AngleAxis(_twist, _twistAxis); // opposition: twist first, then flex
                        }

                        bone.localRotation = q * _rest[f, j];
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

        /// <summary>A bone or helper of this glove by name (e.g. "wrist_screen_L"), or null.</summary>
        public Transform Find(string name) => Root != null ? FindDeep(Root, name) : null;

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
