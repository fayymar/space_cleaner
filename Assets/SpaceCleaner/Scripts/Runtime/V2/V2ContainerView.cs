using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Presentation of the storage containers (V2.2, up to 6): one model per owned container (V2.4: the approved shipping crate
    /// EQUIPMENT-01 A; the factory container is the fallback). Parked containers
    /// wait beside the furnace, anchored ones float where the player left them (drones unload into them), the towed one follows the
    /// player on a short virtual tow line (no winch, no harpoon). Each has a collider for aiming and a <see cref="V2ContainerInteractable"/>.
    /// The Core holds the state (mode, position, hold); only the towed container's position is driven from here.
    /// </summary>
    public sealed class V2ContainerView : MonoBehaviour
    {
        public const float TowDistance = 4.5f;
        public const float Size = 3.2f;
        public const string ModelRole = "equip:shipping_crate";
        private const string FactoryRole = "equip:tow_container";

        public static V2ContainerView Instance { get; private set; }

        private sealed class Visual
        {
            public Transform Root;
            public Light Lamp;
            public Vector3 Velocity;
        }

        private readonly List<Visual> _visuals = new List<Visual>();
        private Material _fallback;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public Vector3 WorldPositionOf(int index) => index >= 1 && index <= _visuals.Count ? _visuals[index - 1].Root.position : Vector3.zero;

        private void LateUpdate()
        {
            var root = V2Root.Active;
            if (root == null || root.Containers == null)
            {
                return;
            }

            var items = root.Containers.Items;
            while (_visuals.Count < items.Count)
            {
                var c = items[_visuals.Count];
                _visuals.Add(Create(c.Index, V2Space.ToWorld(c.X, c.Y, c.Z)));
            }

            for (int i = 0; i < _visuals.Count; i++)
            {
                var v = _visuals[i];
                bool owned = i < items.Count;
                if (v.Root.gameObject.activeSelf != owned)
                {
                    v.Root.gameObject.SetActive(owned);
                }

                if (!owned)
                {
                    continue;
                }

                var c = items[i];
                Vector3 target = V2Space.ToWorld(c.X, c.Y, c.Z);
                if (c.Mode == V2ContainerMode.Towed && root.Player != null && !root.PlayerInAir)
                {
                    var head = root.Player.Head;
                    target = head.position - head.forward * TowDistance - head.up * 1.2f;
                    v.Root.position = Vector3.SmoothDamp(v.Root.position, target, ref v.Velocity, 0.6f, 30f, Time.deltaTime);
                    var look = head.position - v.Root.position;
                    if (look.sqrMagnitude > 0.01f)
                    {
                        v.Root.rotation = Quaternion.Slerp(v.Root.rotation, Quaternion.LookRotation(look.normalized, Vector3.up), Time.deltaTime * 2f);
                    }
                }
                else
                {
                    if (c.Mode == V2ContainerMode.Towed)
                    {
                        // the player is inside: the container is solid and waits beside the airlock, not in its mouth
                        target = V2Space.ToWorld(V2ContainerField.WaitX, V2ContainerField.WaitY, V2ContainerField.WaitZ);
                    }

                    v.Root.position = Vector3.SmoothDamp(v.Root.position, target, ref v.Velocity, 0.5f, 40f, Time.deltaTime);
                }

                float fill = root.Containers.Capacity > 0 ? (float)c.Count / root.Containers.Capacity : 0f;
                v.Lamp.color = Color.Lerp(new Color(0.3f, 0.95f, 1f), new Color(1f, 0.45f, 0.2f), fill);
                v.Lamp.intensity = c.Mode == V2ContainerMode.Towed ? 2.2f : 1.3f;
            }
        }

        private Visual Create(int index, Vector3 at)
        {
            var go = new GameObject("V2Container_" + index);
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var art = ArtLibrary.Active;
            string role = art == null ? null : art.Find(ModelRole) != null ? ModelRole : art.Find(FactoryRole) != null ? FactoryRole : null;
            var model = role != null ? art.VariantMesh(role, 0, 0) : null;
            var m = new GameObject("Model");
            m.transform.SetParent(go.transform, false);
            if (model != null)
            {
                // the model of the towed container, fitted to its size
                float longest = Mathf.Max(0.01f, Mathf.Max(model.bounds.size.x, Mathf.Max(model.bounds.size.y, model.bounds.size.z)));
                m.transform.localScale = Vector3.one * (Size / longest);
                m.transform.localPosition = -model.bounds.center * (Size / longest);
                m.AddComponent<MeshFilter>().sharedMesh = model;
                var r = m.AddComponent<MeshRenderer>();
                r.sharedMaterials = art.MaterialsFor(model);
                LookMaterials.Register(r, LookSurface.Container);
            }
            else
            {
                _fallback ??= RuntimeMaterials.CreateLit("V2Container_Mat", new Color(0.3f, 0.33f, 0.38f), Color.black, 0.4f);
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(box.GetComponent<Collider>());
                box.transform.SetParent(m.transform, false);
                box.transform.localScale = new Vector3(2.2f, 2f, Size);
                box.GetComponent<Renderer>().sharedMaterial = _fallback;
            }

            // aiming collider (the player cannot fly into it: trigger-free solid, small) and the interaction
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(2.2f, 2f, Size);
            go.AddComponent<V2ContainerInteractable>().Index = index;
            var lampGo = new GameObject("Lamp");
            lampGo.transform.SetParent(go.transform, false);
            lampGo.transform.localPosition = new Vector3(0f, 1.3f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.range = 7f;
            lamp.shadows = LightShadows.None;
            return new Visual { Root = go.transform, Lamp = lamp };
        }
    }

    /// <summary>E at a storage container: leave it here (towed), unload the backpack into it, or take it on the tow line.</summary>
    public sealed class V2ContainerInteractable : MonoBehaviour, IV2Interactable
    {
        public int Index;

        private V2StorageContainer Container(V2Root root) => root != null && root.Containers != null ? root.Containers.Find(Index) : null;

        public bool CanInteract(V2Root root) => Container(root) != null && Index <= root.Containers.Owned;

        public V2ContainerAction NextAction(V2Root root)
        {
            var c = Container(root);
            if (c == null)
            {
                return V2ContainerAction.None;
            }

            if (c.Mode == V2ContainerMode.Towed)
            {
                return V2ContainerAction.Anchored;
            }

            return root.BackpackCount > 0 && root.Containers.Free(c) > 0 ? V2ContainerAction.Unloaded : V2ContainerAction.Towed;
        }

        public string Prompt(V2Root root)
        {
            var c = Container(root);
            return c == null ? "" : V2Text.ContainerPrompt(NextAction(root), Index, c.Count, root.Containers.Capacity, root.BackpackCount);
        }

        public void Interact(V2Root root) => root.UseContainer(Container(root));
    }
}
