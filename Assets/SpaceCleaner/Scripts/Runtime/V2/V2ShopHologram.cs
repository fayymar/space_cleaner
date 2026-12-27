using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The hologram of the selected item on the shop screen: the item's own model from the game, see-through blue with thin
    /// outlines, turning slowly above a round stand; the mouse can turn it. The part the upgrade changes is tinted orange.
    /// It has its own view and its own texture and is drawn with a command buffer, only on request, so it costs nothing while
    /// the shop is closed and never appears in the world. Visual only.
    /// </summary>
    public sealed class V2ShopHologram : IDisposable
    {
        /// <summary>The changed part, in the model's box scaled to -1 … 1 (x right, y up, z forward).</summary>
        public readonly struct Part
        {
            public readonly Vector3 Min, Max;
            /// <summary>The same part on both sides of the model.</summary>
            public readonly bool Mirror;

            public Part(float x0, float x1, float y0, float y1, float z0, float z1, bool mirror = false)
            {
                Min = new Vector3(x0, y0, z0);
                Max = new Vector3(x1, y1, z1);
                Mirror = mirror;
            }

            public Vector3 Centre => (Min + Max) * 0.5f;
        }

        private struct Piece
        {
            public Mesh Mesh;
            public Matrix4x4 Local;
        }

        private sealed class Model
        {
            public readonly List<Piece> Pieces = new List<Piece>();
            public Bounds Bounds;
        }

        public const int Size = 512;
        private const float SpinDegrees = 18f, RestAfterDrag = 1.5f, Fov = 24f, Radius = 1f;
        /// <summary>A new item starts turned so that its changed part is in view: from the front right, or from the left side.</summary>
        private const float FrontYaw = 145f, LeftYaw = 235f;
        private const float StandY = -0.92f;

        private readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        private Material _body, _stand;
        private Mesh _ring;
        private RenderTexture _texture;
        private CommandBuffer _cmd;
        private float _yaw = FrontYaw, _pitch, _rest;
        private string _shown;
        private bool _missing;
        private Matrix4x4 _pose = Matrix4x4.identity, _viewProjection = Matrix4x4.identity;

        /// <summary>The picture, transparent around the item; null before the first drawing.</summary>
        public Texture Picture => _texture;

        /// <summary>Drawings made so far (tests: none while the shop is closed).</summary>
        public int Drawn { get; private set; }

        /// <summary>Which model shows an item; null when the game has none (the shop keeps the icon).</summary>
        public static string RoleOf(string itemId)
        {
            if (itemId == null) return null;
            if (Starts(itemId, "graviton")) return V2ViewModelHost.GravitonRole;
            if (Starts(itemId, "gravity")) return "tool:gravity";
            if (Starts(itemId, "net")) return "tool:net";
            if (Starts(itemId, "phase")) return V2ViewModelHost.PhaseRole;
            if (Starts(itemId, "relay")) return V2ViewModelHost.RelayRole;
            if (Starts(itemId, "container")) return V2ContainerView.ModelRole;
            if (Starts(itemId, "collector")) return DroneRig;
            if (Starts(itemId, "furnace")) return V23ShipArt.FurnaceRole;
            switch (itemId)
            {
                case "backpack": return "gear:cargo";
                case "oxygen": return "v24:oxygen_tank";
                case "jetpack": return "gear:jetpack";
                default: return null;
            }
        }

        private const string DroneRig = "drone:rig";

        private static bool Starts(string s, string head) => s.StartsWith(head, StringComparison.Ordinal);

        /// <summary>The part of the model an item changes. False when it is the whole thing (one more container, one more drone).</summary>
        public static bool PartOf(string itemId, out Part part)
        {
            part = default;
            switch (itemId)
            {
                case "container_count":
                case "collector_count":
                case null:
                    return false;
                case "backpack": part = new Part(-0.75f, 0.75f, -0.6f, 0.6f, -1.1f, 1.1f); return true;
                case "oxygen": part = new Part(-1.1f, 1.1f, -0.45f, 0.45f, -1.1f, 1.1f); return true;
                case "jetpack": part = new Part(-1.1f, 1.1f, -1.1f, -0.4f, -1.1f, 1.1f); return true;
                case "furnace_yield": part = new Part(-1.1f, 1.1f, -1.1f, 1.1f, -1.1f, -0.7f); return true;
                case "container_capacity": part = new Part(-1.1f, 1.1f, -1.1f, 1.1f, -0.5f, 0.5f); return true;
                case "collector_radius": part = new Part(-0.45f, 0.45f, -0.5f, 0.6f, 0.4f, 1.1f); return true;
                case "collector_capacity": part = new Part(-0.45f, 0.45f, -0.7f, 0.7f, -1.1f, 0.1f); return true;
                case "collector_speed": part = new Part(-0.6f, 0.6f, -1.1f, -0.45f, -1.1f, 1.1f); return true;
                case "collector_power": part = new Part(0.55f, 1.1f, -1.1f, 1.1f, -1.1f, 1.1f, mirror: true); return true;
            }

            // tools: the emitter, the left side, the top, the rear. The upgrade tiers sit in the same places.
            if (itemId.EndsWith("_capacity", StringComparison.Ordinal)) part = new Part(-1.1f, -0.04f, 0.1f, 0.85f, -0.6f, 0.25f);
            else if (itemId.EndsWith("_rate", StringComparison.Ordinal) || itemId.EndsWith("_cooldown", StringComparison.Ordinal)) part = new Part(-1.1f, 1.1f, 0.45f, 1.1f, -0.5f, 0.5f);
            else if (itemId.EndsWith("_power", StringComparison.Ordinal)) part = new Part(-1.1f, 1.1f, 0f, 1.1f, -1.1f, -0.45f);
            else part = new Part(-1.1f, 1.1f, -1.1f, 1.1f, 0.62f, 1.1f);
            return true;
        }

        public bool Has(string itemId) => !_missing && Find(RoleOf(itemId)) != null;

        /// <summary>Turns the model with the mouse (GUI pixels); it goes on turning by itself a moment later.</summary>
        public void Drag(Vector2 delta)
        {
            _yaw -= delta.x * 0.5f;
            _pitch = Mathf.Clamp(_pitch + delta.y * 0.35f, -40f, 40f);
            _rest = RestAfterDrag;
        }

        /// <summary>Draws the item into <see cref="Picture"/>. False when there is no model for it.</summary>
        public bool Draw(string itemId, float dt, float flash)
        {
            var model = _missing ? null : Find(RoleOf(itemId));
            if (model == null || !Ready())
            {
                return false;
            }

            if (itemId != _shown)
            {
                _shown = itemId;
                _yaw = PartOf(itemId, out var side) && !side.Mirror && side.Max.x <= 0f ? LeftYaw : FrontYaw;
                _pitch = _rest = 0f;
            }

            _rest -= dt;
            if (_rest <= 0f)
            {
                _yaw += SpinDegrees * dt;
                _pitch = Mathf.MoveTowards(_pitch, 0f, 20f * dt);
            }

            var b = model.Bounds;
            float scale = Radius / Mathf.Max(1e-4f, b.extents.magnitude);
            _pose = Matrix4x4.Rotate(Quaternion.Euler(_pitch, 0f, 0f) * Quaternion.Euler(0f, _yaw, 0f)) * Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-b.center);
            var toBox = Matrix4x4.Scale(new Vector3(1f / Mathf.Max(1e-4f, b.extents.x), 1f / Mathf.Max(1e-4f, b.extents.y), 1f / Mathf.Max(1e-4f, b.extents.z)))
                * Matrix4x4.Translate(-b.center) * _pose.inverse;
            bool hot = PartOf(itemId, out var part);
            _body.SetMatrix(ToModelId, toBox);
            _body.SetVector(HotMinId, hot ? (Vector4)part.Min : Vector4.one * 2f);
            _body.SetVector(HotMaxId, hot ? (Vector4)part.Max : Vector4.one * 3f);
            _body.SetFloat(MirrorId, part.Mirror ? 1f : 0f);
            _body.SetFloat(FlashId, flash);
            _stand.SetFloat(FlashId, flash * 0.6f);

            // a view of its own: slightly from above, the whole turning circle of the model fits
            var eye = Quaternion.Euler(14f, 0f, 0f) * new Vector3(0f, 0f, -5.6f) + new Vector3(0f, -0.06f, 0f);
            var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eye, Quaternion.Euler(14f, 0f, 0f), Vector3.one).inverse;
            var projection = Matrix4x4.Perspective(Fov, 1f, 1f, 12f);
            _viewProjection = projection * view;

            _cmd.Clear();
            _cmd.SetRenderTarget(_texture);
            _cmd.ClearRenderTarget(true, true, new Color(UiTheme.Cyan.r, UiTheme.Cyan.g, UiTheme.Cyan.b, 0f));
            _cmd.SetViewProjectionMatrices(view, projection);
            _cmd.SetGlobalVector(CameraPosId, eye); // each camera of the frame sets its own again
            _cmd.DrawMesh(_ring, Matrix4x4.Translate(new Vector3(0f, StandY, 0f)), _stand, 0, BodyPass);
            for (int pass = 0; pass <= BodyPass; pass++)
            {
                foreach (var p in model.Pieces)
                {
                    for (int s = 0; s < p.Mesh.subMeshCount; s++)
                    {
                        _cmd.DrawMesh(p.Mesh, _pose * p.Local, _body, s, pass);
                    }
                }
            }

            var active = RenderTexture.active;
            Graphics.ExecuteCommandBuffer(_cmd);
            RenderTexture.active = active;
            Drawn++;
            return true;
        }

        /// <summary>Where the changed part (or the middle of the model) is in the picture: 0..1, y down.</summary>
        public Vector2 PartPoint(string itemId)
        {
            var model = Find(RoleOf(itemId));
            if (model == null)
            {
                return new Vector2(0.5f, 0.5f);
            }

            var c = PartOf(itemId, out var part) ? Vector3.Min(Vector3.one * 0.95f, Vector3.Max(Vector3.one * -0.95f, part.Centre)) : Vector3.zero;
            var at = _pose.MultiplyPoint3x4(model.Bounds.center + Vector3.Scale(c, model.Bounds.extents));
            var p = _viewProjection * new Vector4(at.x, at.y, at.z, 1f);
            return p.w <= 0f ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f + 0.5f * p.x / p.w, 0.5f - 0.5f * p.y / p.w);
        }

        private static readonly int ToModelId = Shader.PropertyToID("_ToModel"), HotMinId = Shader.PropertyToID("_HotMin"), HotMaxId = Shader.PropertyToID("_HotMax"),
            MirrorId = Shader.PropertyToID("_Mirror"), FlashId = Shader.PropertyToID("_Flash"), CameraPosId = Shader.PropertyToID("_WorldSpaceCameraPos");

        private const int BodyPass = 2;

        private bool Ready()
        {
            if (_texture == null && !_missing)
            {
                var shader = Resources.Load<Shader>("V2/ShopHologram");
                if (shader == null || !shader.isSupported || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                {
                    _missing = true; // no screen (tests) or no shader: the icons stay
                    return false;
                }

                _body = new Material(shader) { name = "ShopHologram", hideFlags = HideFlags.DontSave };
                _stand = new Material(shader) { name = "ShopHologramStand", hideFlags = HideFlags.DontSave };
                _stand.SetFloat("_Fill", 0.12f);
                _ring = Stand();
                _cmd = new CommandBuffer { name = "SC.ShopHologram" };
                _texture = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { name = "ShopHologram", antiAliasing = 4, hideFlags = HideFlags.DontSave };
            }

            if (_texture != null && !_texture.IsCreated())
            {
                _texture.Create(); // also after the graphics device was lost
            }

            return !_missing;
        }

        private Model Find(string role)
        {
            if (role == null)
            {
                return null;
            }

            if (_models.TryGetValue(role, out var known))
            {
                return known;
            }

            var art = ArtLibrary.Active;
            var m = new Model();
            if (art != null && role == DroneRig)
            {
                if (art.DroneRig != null)
                {
                    var root = art.DroneRig.transform.worldToLocalMatrix;
                    foreach (var r in art.DroneRig.GetComponentsInChildren<Renderer>(true))
                    {
                        var mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                        Add(m, mesh, root * r.transform.localToWorldMatrix);
                    }
                }

                if (m.Pieces.Count == 0)
                {
                    Add(m, art.VariantMesh("drone:collector", 0, 0), Matrix4x4.identity);
                }
            }
            else if (role == V23ShipArt.FurnaceRole)
            {
                var furnace = ExternalArtOverlay.ActiveExtra(role);
                var lods = furnace?.variants[0].lods;
                Add(m, lods != null && lods.Length > 0 ? lods[Mathf.Min(1, lods.Length - 1)] : art != null ? art.VariantMesh("station:recycler", 0, 0) : null, Matrix4x4.identity);
            }
            else if (art != null)
            {
                Add(m, art.VariantMesh(role, 0, 0), Matrix4x4.identity);
            }

            var model = m.Pieces.Count > 0 ? m : null;
            _models[role] = model;
            return model;
        }

        private static void Add(Model m, Mesh mesh, Matrix4x4 local)
        {
            if (mesh == null)
            {
                return;
            }

            for (int i = 0; i < 8; i++)
            {
                var corner = mesh.bounds.center + Vector3.Scale(mesh.bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                var p = local.MultiplyPoint3x4(corner);
                if (m.Pieces.Count == 0 && i == 0)
                {
                    m.Bounds = new Bounds(p, Vector3.zero);
                }
                else
                {
                    m.Bounds.Encapsulate(p);
                }
            }

            m.Pieces.Add(new Piece { Mesh = mesh, Local = local });
        }

        /// <summary>A flat round stand: a disc, a gap and a thin rim.</summary>
        private static Mesh Stand()
        {
            const int n = 72;
            var radii = new[] { 0f, 0.62f, 0.68f, 0.72f };
            var v = new List<Vector3>();
            var normals = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                foreach (float r in radii)
                {
                    v.Add(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                    normals.Add(Vector3.up);
                }
            }

            for (int i = 0; i < n; i++)
            {
                foreach (int k in new[] { 0, 2 })
                {
                    int a = i * 4 + k, b = a + 4;
                    t.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                }
            }

            var mesh = new Mesh { name = "ShopHologramStand", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v);
            mesh.SetNormals(normals);
            mesh.SetTriangles(t, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Dispose()
        {
            _cmd?.Release();
            foreach (var o in new UnityEngine.Object[] { _texture, _body, _stand, _ring })
            {
                if (o != null)
                {
                    UnityEngine.Object.Destroy(o);
                }
            }

            _texture = null;
        }
    }
}
