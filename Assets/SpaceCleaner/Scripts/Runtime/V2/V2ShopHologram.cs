using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Holograms on the shop screen: the item's own model from the game, see-through blue with thin outlines, slowly turning to
    /// and fro above a round stand (never away from its callouts); the mouse turns it freely. The part an upgrade changes is
    /// tinted orange. Up to <see cref="Views"/> large pictures and small still ones for the rows below. Everything has its own
    /// view and texture and is drawn with a command buffer, only on request: nothing is drawn while the shop is closed and
    /// nothing appears in the world. Visual only.
    /// </summary>
    public sealed class V2ShopHologram : IDisposable
    {
        /// <summary>The changed part, in the model's box scaled to -1 … 1 (x right, y up, z forward).</summary>
        public readonly struct Part
        {
            public readonly Vector3 Min, Max;
            /// <summary>The same part on both sides of the model.</summary>
            public readonly bool Mirror;

            private readonly float _lift;

            /// <param name="lift">Moves the callout point up from the middle: a tool's grip makes its box taller than the emitter.</param>
            public Part(float x0, float x1, float y0, float y1, float z0, float z1, bool mirror = false, float lift = 0f)
            {
                Min = new Vector3(x0, y0, z0);
                Max = new Vector3(x1, y1, z1);
                Mirror = mirror;
                _lift = lift;
            }

            public Vector3 Centre => (Min + Max) * 0.5f + new Vector3(0f, _lift, 0f);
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

        /// <summary>One large picture: its texture, its turn and the pose of the last drawing.</summary>
        private sealed class View
        {
            public RenderTexture Texture;
            public string Role;
            public float UserYaw, Pitch, Rest;
            public Matrix4x4 Pose = Matrix4x4.identity;
        }

        /// <summary>Large pictures at once (the gear tab shows three items side by side).</summary>
        public const int Views = 3;
        public const int Size = 768, SmallSize = 192;
        private const float SwayDegrees = 28f, SwaySpeed = 0.45f, RestAfterDrag = 1.5f, Fov = 24f;
        private const float StandY = -0.95f;
        private static readonly Color Unowned = new Color(0.4f, 0.47f, 0.53f);

        private readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        private readonly Dictionary<string, RenderTexture> _small = new Dictionary<string, RenderTexture>();
        private readonly View[] _views = { new View(), new View(), new View() };
        private Material _body, _grey, _stand;
        private Mesh _ring;
        private CommandBuffer _cmd;
        private float _time;
        private bool _missing;

        /// <summary>The large picture of a view, transparent around the item; null before the first drawing.</summary>
        public Texture Picture(int view) => _views[view].Texture;

        /// <summary>The view shows this item's model (its picture belongs to the item).</summary>
        public bool Shows(int view, string itemId) => _views[view].Texture != null && _views[view].Role != null && _views[view].Role == RoleOf(itemId);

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
                case "collector_power": part = new Part(0.55f, 1.1f, -1.1f, 0.1f, -1.1f, 1.1f, mirror: true); return true;
            }

            // tools: the emitter, the sides, the top, the rear. The upgrade tiers sit in the same places.
            if (itemId.EndsWith("_capacity", StringComparison.Ordinal)) part = new Part(0.04f, 1.1f, 0.1f, 0.85f, -0.6f, 0.25f, mirror: true);
            else if (itemId.EndsWith("_rate", StringComparison.Ordinal) || itemId.EndsWith("_cooldown", StringComparison.Ordinal)) part = new Part(-1.1f, 1.1f, 0.45f, 1.1f, -0.5f, 0.5f);
            else if (itemId.EndsWith("_power", StringComparison.Ordinal)) part = new Part(-1.1f, 1.1f, 0f, 1.1f, -1.1f, -0.45f);
            else part = new Part(-1.1f, 1.1f, -1.1f, 1.1f, 0.62f, 1.1f, lift: 0.4f);
            return true;
        }

        public bool Has(string itemId) => !_missing && Find(RoleOf(itemId)) != null;

        /// <summary>Turns a view with the mouse (GUI pixels); it glides back a moment later.</summary>
        public void Drag(int view, Vector2 delta)
        {
            var v = _views[view];
            v.UserYaw = Mathf.Repeat(v.UserYaw - delta.x * 0.5f + 180f, 360f) - 180f;
            v.Pitch = Mathf.Clamp(v.Pitch + delta.y * 0.35f, -40f, 40f);
            v.Rest = RestAfterDrag;
        }

        /// <summary>The turn that shows every callout: tools with the emitter to the right, the recycler's intake towards the player.</summary>
        private static float BaseYaw(string role) => role.StartsWith("tool:", StringComparison.Ordinal) ? 122f : role == V23ShipArt.FurnaceRole ? 28f : 145f;

        /// <summary>Draws an item into a view; <paramref name="marked"/> tints the part it changes. False when there is no model for it.</summary>
        public bool Draw(int view, string itemId, float dt, float flash, bool marked = true)
        {
            string role = RoleOf(itemId);
            var model = _missing ? null : Find(role);
            if (model == null || !Ready())
            {
                return false;
            }

            var v = _views[view];
            if (v.Role != role)
            {
                v.Role = role;
                v.UserYaw = v.Pitch = v.Rest = 0f;
            }

            if (view == 0)
            {
                _time += dt;
            }

            v.Rest -= dt;
            if (v.Rest <= 0f)
            {
                v.UserYaw = Mathf.MoveTowards(v.UserYaw, 0f, 60f * dt);
                v.Pitch = Mathf.MoveTowards(v.Pitch, 0f, 20f * dt);
            }

            Prepare(ref v.Texture, Size, "ShopHologram" + view);
            v.Pose = Pose(model, BaseYaw(role) + v.UserYaw + SwayDegrees * Mathf.Sin(_time * SwaySpeed), v.Pitch);
            Part part = default;
            bool hot = marked && PartOf(itemId, out part);
            SetPart(_body, model, v.Pose, hot, part);
            _body.SetFloat(FlashId, flash);
            _stand.SetFloat(FlashId, flash * 0.6f);
            Render(v.Texture, model, v.Pose, _body, true);
            return true;
        }

        /// <summary>
        /// Makes the small still picture of an item, blue when owned, grey when not. True when it was made now (the caller spreads
        /// them over frames).
        /// </summary>
        public bool PrepareSmall(string itemId, bool owned)
        {
            string role = RoleOf(itemId);
            var model = _missing ? null : Find(role);
            string key = role + (owned ? "+" : "-");
            if (model == null || !Ready() || (_small.TryGetValue(key, out var t) && t != null && t.IsCreated()))
            {
                return false;
            }

            Prepare(ref t, SmallSize, "ShopSmall " + key);
            _small[key] = t;
            var pose = Pose(model, BaseYaw(role), 0f);
            var material = owned ? _body : _grey;
            SetPart(material, model, pose, false, default);
            material.SetFloat(FlashId, 0f);
            Render(t, model, pose, material, false);
            return true;
        }

        /// <summary>The small picture made by <see cref="PrepareSmall"/>, or null.</summary>
        public Texture Small(string itemId, bool owned) => _small.TryGetValue(RoleOf(itemId) + (owned ? "+" : "-"), out var t) ? t : null;

        private static Matrix4x4 Pose(Model model, float yaw, float pitch)
        {
            // as large as the picture allows: the turning circle in width, the model's own height
            var b = model.Bounds;
            float round = new Vector2(b.extents.x, b.extents.z).magnitude;
            float scale = Mathf.Min(1.08f / Mathf.Max(1e-4f, round), 0.86f / Mathf.Max(1e-4f, b.extents.y));
            return Matrix4x4.Rotate(Quaternion.Euler(pitch, 0f, 0f) * Quaternion.Euler(0f, yaw, 0f)) * Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-b.center);
        }

        private static void SetPart(Material m, Model model, Matrix4x4 pose, bool hot, Part part)
        {
            var b = model.Bounds;
            m.SetMatrix(ToModelId, Matrix4x4.Scale(new Vector3(1f / Mathf.Max(1e-4f, b.extents.x), 1f / Mathf.Max(1e-4f, b.extents.y), 1f / Mathf.Max(1e-4f, b.extents.z)))
                * Matrix4x4.Translate(-b.center) * pose.inverse);
            m.SetVector(HotMinId, hot ? (Vector4)part.Min : Vector4.one * 2f);
            m.SetVector(HotMaxId, hot ? (Vector4)part.Max : Vector4.one * 3f);
            m.SetFloat(MirrorId, part.Mirror ? 1f : 0f);
        }

        // one view for all pictures: slightly from above
        private static readonly Vector3 Eye = Quaternion.Euler(14f, 0f, 0f) * new Vector3(0f, 0f, -5.6f) + new Vector3(0f, -0.06f, 0f);
        private static readonly Matrix4x4 ViewMatrix = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(Eye, Quaternion.Euler(14f, 0f, 0f), Vector3.one).inverse;
        private static readonly Matrix4x4 Projection = Matrix4x4.Perspective(Fov, 1f, 1f, 12f);

        private void Render(RenderTexture target, Model model, Matrix4x4 pose, Material material, bool stand)
        {
            var clear = material == _grey ? Unowned : UiTheme.Cyan;
            _cmd.Clear();
            _cmd.SetRenderTarget(target);
            _cmd.ClearRenderTarget(true, true, new Color(clear.r, clear.g, clear.b, 0f));
            _cmd.SetViewProjectionMatrices(ViewMatrix, Projection);
            _cmd.SetGlobalVector(CameraPosId, Eye); // each camera of the frame sets its own again
            if (stand)
            {
                _cmd.DrawMesh(_ring, Matrix4x4.Translate(new Vector3(0f, StandY, 0f)), _stand, 0, BodyPass);
            }

            for (int pass = 0; pass <= BodyPass; pass++)
            {
                foreach (var p in model.Pieces)
                {
                    for (int s = 0; s < p.Mesh.subMeshCount; s++)
                    {
                        _cmd.DrawMesh(p.Mesh, pose * p.Local, material, s, pass);
                    }
                }
            }

            var active = RenderTexture.active;
            Graphics.ExecuteCommandBuffer(_cmd);
            RenderTexture.active = active;
            Drawn++;
        }

        /// <summary>
        /// Where the part an item changes (or the middle of the model) is in a view's picture: 0..1, y down. A part on both
        /// sides is marked on the side towards the player.
        /// </summary>
        public Vector2 PartPoint(int view, string itemId)
        {
            var model = Find(RoleOf(itemId));
            if (model == null)
            {
                return new Vector2(0.5f, 0.5f);
            }

            bool has = PartOf(itemId, out var part);
            var c = has ? Vector3.Min(Vector3.one * 0.95f, Vector3.Max(Vector3.one * -0.95f, part.Centre)) : Vector3.zero;
            var at = Place(view, model, c);
            if (has && part.Mirror)
            {
                var other = Place(view, model, new Vector3(-c.x, c.y, c.z));
                at = (other - Eye).sqrMagnitude < (at - Eye).sqrMagnitude ? other : at;
            }

            var p = Projection * ViewMatrix * new Vector4(at.x, at.y, at.z, 1f);
            return p.w <= 0f ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f + 0.5f * p.x / p.w, 0.5f - 0.5f * p.y / p.w);
        }

        private Vector3 Place(int view, Model model, Vector3 inBox) =>
            _views[view].Pose.MultiplyPoint3x4(model.Bounds.center + Vector3.Scale(inBox, model.Bounds.extents));

        private static readonly int ToModelId = Shader.PropertyToID("_ToModel"), HotMinId = Shader.PropertyToID("_HotMin"), HotMaxId = Shader.PropertyToID("_HotMax"),
            MirrorId = Shader.PropertyToID("_Mirror"), FlashId = Shader.PropertyToID("_Flash"), CameraPosId = Shader.PropertyToID("_WorldSpaceCameraPos");

        private const int BodyPass = 2;

        private bool Ready()
        {
            if (_body == null && !_missing)
            {
                var shader = Resources.Load<Shader>("V2/ShopHologram");
                if (shader == null || !shader.isSupported || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                {
                    _missing = true; // no screen (tests) or no shader: the icons stay
                    return false;
                }

                _body = new Material(shader) { name = "ShopHologram", hideFlags = HideFlags.DontSave };
                _grey = new Material(shader) { name = "ShopHologramUnowned", hideFlags = HideFlags.DontSave };
                _grey.SetColor("_Color", Unowned);
                _stand = new Material(shader) { name = "ShopHologramStand", hideFlags = HideFlags.DontSave };
                _stand.SetFloat("_Fill", 0.12f);
                _ring = Stand();
                _cmd = new CommandBuffer { name = "SC.ShopHologram" };
            }

            return !_missing;
        }

        private static void Prepare(ref RenderTexture t, int size, string name)
        {
            if (t == null)
            {
                t = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { name = name, antiAliasing = 4, hideFlags = HideFlags.DontSave };
            }

            if (!t.IsCreated())
            {
                t.Create(); // also after the graphics device was lost
            }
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
            var all = new List<UnityEngine.Object> { _body, _grey, _stand, _ring };
            all.AddRange(_small.Values);
            foreach (var v in _views)
            {
                all.Add(v.Texture);
            }

            foreach (var o in all)
            {
                if (o != null)
                {
                    UnityEngine.Object.Destroy(o);
                }
            }

            _small.Clear();
        }
    }
}
