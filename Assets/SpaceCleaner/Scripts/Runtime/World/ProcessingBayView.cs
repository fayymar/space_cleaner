using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass C (owner requirement 6), PROPOSAL for visual approval: the mother ship's processing bay — an open
    /// industrial deck under the hull with one slot per processing module of <see cref="ProcessingModuleCatalog"/>. A
    /// module's equipment (a ready-made model, ExternalArtOverlay extra "bay:&lt;module id&gt;") appears when it is
    /// installed; its work light tells what it improves: blue = fuel, orange = credits, violet = components, white =
    /// throughput (two effects = both colours). Purely visual: the economy and the purchase flow are unchanged, nothing is
    /// saved here (the installed set comes from the session), and without the overlay this is a no-op.
    /// </summary>
    public sealed class ProcessingBayView : MonoBehaviour
    {
        public const string DeckRole = "bay:deck";
        public const float PollSeconds = 0.5f;

        /// <summary>Capture/QA: show this many modules (catalog order) regardless of the save; -1 = follow the game.
        /// Honoured only in QA mode (<see cref="QaOverrides.Active"/>).</summary>
        public static int ForcedCount
        {
            get => QaOverrides.BayModules;
            set => QaOverrides.BayModules = value;
        }

        public static readonly Color FuelColor = new Color(0.3f, 0.62f, 1f);
        public static readonly Color CreditsColor = new Color(1f, 0.55f, 0.15f);
        public static readonly Color ComponentsColor = new Color(0.72f, 0.38f, 1f);
        public static readonly Color ThroughputColor = new Color(0.92f, 0.96f, 1f);

        // deck under the default hull (ship space, Unity axes): 3 x 3 slots
        public static readonly Vector3 DeckCentre = new Vector3(0f, -5.2f, 8f);
        private static readonly Vector3[] Slots =
        {
            new Vector3(-6.5f, 0f, -6f), new Vector3(0f, 0f, -6f), new Vector3(6.5f, 0f, -6f),
            new Vector3(-6.5f, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(6.5f, 0f, 0f),
            new Vector3(-6.5f, 0f, 6f), new Vector3(0f, 0f, 6f), new Vector3(6.5f, 0f, 6f),
        };

        private sealed class Slot
        {
            public string ModuleId;
            public GameObject Model;
        }

        private readonly List<Slot> _slots = new List<Slot>();
        private System.Func<string, bool> _isInstalled;
        private float _next;

        /// <summary>Modules currently shown (tests).</summary>
        public int ShownCount { get; private set; }

        /// <summary>Slots (one per catalog module, up to 9).</summary>
        public int SlotCount => _slots.Count;

        /// <summary>The fixed deck-local position of slot <paramref name="i"/> (tests, layout checks).</summary>
        public static Vector3 SlotPosition(int i) => Slots[i];

        public static ProcessingBayView Install(Transform ship, GameRoot root)
        {
            if (root == null)
            {
                return null;
            }

            // the session is read live: a load or a new game replaces it and the bay follows without a re-install
            var catalog = root.Session != null ? root.Session.ModuleCatalog : ProcessingModuleCatalog.CreateDefaults();
            return Install(ship, catalog, id => root.Session != null && root.Session.IsModuleInstalled(id));
        }

        /// <summary>Install with an explicit "is this module installed" source (the game passes the live session).</summary>
        public static ProcessingBayView Install(Transform ship, ProcessingModuleCatalog catalog, System.Func<string, bool> isInstalled)
        {
            var deckArt = ExternalArtOverlay.ActiveExtra(DeckRole);
            if (ship == null || deckArt == null || catalog == null)
            {
                return null;
            }

            var existing = ship.Find("ProcessingBay");
            if (existing != null && existing.TryGetComponent(out ProcessingBayView v0))
            {
                v0._isInstalled = isInstalled;
                v0.Refresh();
                return v0;
            }

            var go = new GameObject("ProcessingBay");
            go.layer = ship.gameObject.layer;
            go.transform.SetParent(ship, false);
            go.transform.localPosition = DeckCentre;
            var view = go.AddComponent<ProcessingBayView>();
            view._isInstalled = isInstalled;
            Model(go.transform, deckArt, "Deck", Vector3.zero, Quaternion.identity);
            var modules = catalog.Modules;
            for (int i = 0; i < modules.Count && i < Slots.Length; i++)
            {
                var def = modules[i];
                var extra = ExternalArtOverlay.ActiveExtra("bay:" + def.Id);
                var slot = new Slot { ModuleId = def.Id };
                if (extra != null)
                {
                    // hangs under the deck (in orbit "under" is just the side away from the hull)
                    slot.Model = Model(go.transform, extra, def.Id, Slots[i] + Vector3.down * 2.2f, Quaternion.identity);
                    AddLights(slot.Model.transform, def);
                    slot.Model.SetActive(false);
                }

                view._slots.Add(slot);
            }

            view.Refresh();
            return view;
        }

        /// <summary>The colours of a module's work light(s): what it improves.</summary>
        public static List<Color> EffectColors(ProcessingModuleDefinition def)
        {
            var c = new List<Color>();
            if (def.FuelPercent > 0)
            {
                c.Add(FuelColor);
            }

            if (def.CreditsPercent > 0)
            {
                c.Add(CreditsColor);
            }

            if (!string.IsNullOrEmpty(def.ComponentId))
            {
                c.Add(ComponentsColor);
            }

            if (def.ThroughputPercent > 0)
            {
                c.Add(ThroughputColor);
            }

            return c;
        }

        private static void AddLights(Transform model, ProcessingModuleDefinition def)
        {
            var colors = EffectColors(def);
            for (int i = 0; i < colors.Count; i++)
            {
                var lg = new GameObject("WorkLight" + i);
                lg.transform.SetParent(model, false);
                lg.transform.localPosition = new Vector3((i - (colors.Count - 1) * 0.5f) * 1.6f, -1.8f, 0f);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = colors[i];
                l.intensity = 2.2f;
                l.range = 7f;
                l.shadows = LightShadows.None;
            }
        }

        private static GameObject Model(Transform parent, ExternalArtOverlay.Entry e, string name, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            var v = e.variants[0];
            var lods = new List<LOD>();
            for (int i = 0; i < v.lods.Length; i++)
            {
                var child = new GameObject("LOD" + i);
                child.layer = go.layer;
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = v.lods[i];
                var r = child.AddComponent<MeshRenderer>();
                r.sharedMaterials = v.materials;
                r.shadowCastingMode = ShadowCastingMode.On;
                lods.Add(new LOD(i == v.lods.Length - 1 ? 0.004f : 0.25f / (i + 1), new Renderer[] { r }));
            }

            if (lods.Count > 1)
            {
                go.AddComponent<LODGroup>().SetLODs(lods.ToArray());
            }

            return go;
        }

        public void Refresh()
        {
            int forced = ForcedCount;
            int shown = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                var slot = _slots[i];
                bool on = forced >= 0 ? i < forced : _isInstalled != null && _isInstalled(slot.ModuleId);
                if (slot.Model != null)
                {
                    if (slot.Model.activeSelf != on)
                    {
                        slot.Model.SetActive(on);
                    }

                    shown += on ? 1 : 0;
                }
            }

            ShownCount = shown;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next)
            {
                return;
            }

            _next = Time.unscaledTime + PollSeconds;
            Refresh();
        }
    }
}
