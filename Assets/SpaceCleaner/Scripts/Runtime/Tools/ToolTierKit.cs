using System;
using System.IO;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// The details that upgrades add to the tool in the hands: lenses, canisters, radiator, cable, stage marks and running
    /// lights. Made by Tools/AssetFactory/export_tool_tiers.py for each tool and stage (Resources/V2/ToolTiers.bytes); drawn
    /// with the shared atlas and glass materials as children of the tool model, so they follow every motion of the hand.
    /// Purely visual.
    /// </summary>
    public sealed class ToolTierKit
    {
        public const string ResourcePath = "V2/ToolTiers";
        public const int Stages = 3;

        /// <summary>Order of the tools in the file.</summary>
        public static readonly string[] Tools = { "gravity", "net", "graviton", "phase", "relay" };

        private const int Solid = 0, Glass = 1, Lights = 2, LightGroups = 3, MeshCount = Lights + LightGroups;

        /// <summary>
        /// Glow of the tool's own lamps by stage (index 0 = a tool without a kit). The finished tool has the full glow of the
        /// model, no more: brighter, its screen and the HUD beside it wash out.
        /// </summary>
        private static readonly float[] GlowByStage = { 1f, 0.45f, 0.7f, 1f };

        /// <summary>How much brighter the added lamps are than the tool's own: small marks and lights, no screens.</summary>
        private const float DetailGlow = 1.5f;

        /// <summary>A working tool with a kit brightens up to this emission.</summary>
        public const float MaxToolGlow = 4.5f;

        /// <summary>
        /// Waves of the running lights per second by stage. A working tool runs up to <see cref="WorkingSpeed"/> times faster:
        /// still under three flashes a second.
        /// </summary>
        private static readonly float[] WavesByStage = { 0f, 0.5f, 1f, 1.7f };
        private const float WorkingSpeed = 1.6f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly MeshFilter[] _filters = new MeshFilter[MeshCount];
        private readonly MeshRenderer[] _renderers = new MeshRenderer[MeshCount];
        private readonly Mesh[][] _meshes = new Mesh[Tools.Length * Stages][];
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private int[] _offsets;
        private byte[] _data;
        private bool _loaded;
        private float _wave;

        /// <summary>Stage shown now, 0 = none.</summary>
        public int Stage { get; private set; }

        /// <summary>The tool of the kit shown now, null = none.</summary>
        public string Tool { get; private set; }

        /// <summary>Factor for the glow of the tool model itself.</summary>
        public float Glow => GlowByStage[Stage];

        public ToolTierKit(Transform model, MeshRenderer like, Material atlas, Material glass)
        {
            for (int i = 0; i < MeshCount; i++)
            {
                var go = new GameObject(i == Solid ? "Upgrades" : i == Glass ? "UpgradeLenses" : "UpgradeLights" + (i - Lights)) { layer = model.gameObject.layer };
                go.transform.SetParent(model, false);
                _filters[i] = go.AddComponent<MeshFilter>();
                var r = _renderers[i] = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = i == Glass ? glass : atlas;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = like.reflectionProbeUsage;
                r.renderingLayerMask = like.renderingLayerMask;
                r.enabled = false;
            }
        }

        /// <summary>Shows the details of a tool at a stage; stage 0 or an unknown tool hides them.</summary>
        public void Show(string tool, int stage)
        {
            int index = tool != null && stage > 0 ? Array.IndexOf(Tools, tool) : -1;
            stage = Mathf.Min(stage, Stages);
            var meshes = index >= 0 ? MeshesOf(index * Stages + stage - 1) : null;
            Stage = meshes != null ? stage : 0;
            Tool = meshes != null ? tool : null;
            for (int i = 0; i < MeshCount; i++)
            {
                var mesh = meshes?[i];
                _filters[i].sharedMesh = mesh;
                _renderers[i].enabled = mesh != null && _renderers[i].sharedMaterial != null;
            }
        }

        /// <summary>Lamps of the details: as bright as the tool's own; the lights run towards the emitter.</summary>
        public void Animate(float glow, float work, float dt)
        {
            if (Stage == 0)
            {
                return;
            }

            glow *= DetailGlow;
            SetGlow(Solid, glow);
            _wave = Mathf.Repeat(_wave + dt * WavesByStage[Stage] * Mathf.Lerp(1f, WorkingSpeed, work), 1f);
            for (int i = 0; i < LightGroups; i++)
            {
                SetGlow(Lights + i, glow * LightAt(_wave - i / (float)LightGroups));
            }
        }

        /// <summary>Brightness of a running light over one wave (0..1): never quite dark.</summary>
        public static float LightAt(float phase)
        {
            float c = 0.5f + 0.5f * Mathf.Cos(phase * 2f * Mathf.PI);
            return 0.25f + 1.05f * c * c;
        }

        /// <summary>Generated meshes are not assets: free them with the view model.</summary>
        public void Dispose()
        {
            foreach (var set in _meshes)
            {
                if (set == null)
                {
                    continue;
                }

                foreach (var mesh in set)
                {
                    if (mesh != null)
                    {
                        UnityEngine.Object.Destroy(mesh);
                    }
                }
            }

            Array.Clear(_meshes, 0, _meshes.Length);
        }

        private void SetGlow(int renderer, float glow)
        {
            if (!_renderers[renderer].enabled)
            {
                return;
            }

            _block.SetColor(EmissionColorId, new Color(glow, glow, glow, 1f));
            _renderers[renderer].SetPropertyBlock(_block);
        }

        private Mesh[] MeshesOf(int set)
        {
            if (_meshes[set] == null && Load())
            {
                using (var r = new BinaryReader(new MemoryStream(_data)))
                {
                    r.BaseStream.Position = _offsets[set];
                    var made = new Mesh[MeshCount];
                    for (int i = 0; i < MeshCount; i++)
                    {
                        made[i] = Read(r, Tools[set / Stages] + " stage " + (set % Stages + 1));
                    }

                    _meshes[set] = made;
                }
            }

            return _meshes[set];
        }

        /// <summary>The file and where each set of meshes begins; false when it is missing or does not match this class.</summary>
        private bool Load()
        {
            if (_loaded)
            {
                return _data != null;
            }

            _loaded = true;
            var file = Resources.Load<TextAsset>(ResourcePath);
            if (file == null)
            {
                return false;
            }

            var data = file.bytes;
            Resources.UnloadAsset(file);
            _offsets = new int[_meshes.Length];
            long at = 0;
            for (int set = 0; set < _offsets.Length; set++)
            {
                _offsets[set] = (int)at;
                for (int i = 0; i < MeshCount; i++)
                {
                    if (at + 8 > data.Length)
                    {
                        return false;
                    }

                    at += 8 + BitConverter.ToInt32(data, (int)at) * 14L + BitConverter.ToInt32(data, (int)at + 4) * 2L;
                }
            }

            if (at != data.Length)
            {
                return false;
            }

            _data = data;
            return true;
        }

        private static Mesh Read(BinaryReader r, string name)
        {
            int count = r.ReadInt32();
            var indices = new ushort[r.ReadInt32()];
            if (count == 0)
            {
                return null;
            }

            var at = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                at[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) * (0.5f / 32767f);
                normals[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()) / 127f;
                r.ReadSByte();
                uv[i] = new Vector2(r.ReadUInt16(), r.ReadUInt16()) / 65535f;
            }

            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = r.ReadUInt16();
            }

            var mesh = new Mesh { name = "Upgrades " + name, hideFlags = HideFlags.DontSave, vertices = at, normals = normals, uv = uv };
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateTangents(); // the atlas has a normal map
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
