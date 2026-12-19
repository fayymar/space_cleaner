using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M22 vertical slice, view side: an exploration site appears in its sector only after its signal was heard (hidden
    /// places are never revealed early). The hulk is a PLACEHOLDER blockout built from primitives (not final art; the
    /// final model replaces it by site id, docs/art/ASSET_INTEGRATION_GUIDE.md). Interactions go through the session:
    /// power panel, lights, pressure, and the finds (each taken once; the view never decides a reward).
    /// </summary>
    public sealed class ExplorationSiteView : MonoBehaviour
    {
        private GameRoot _root;
        private readonly Dictionary<string, GameObject> _built = new Dictionary<string, GameObject>();
        private readonly List<Light> _lights = new List<Light>();
        private float _timer;

        public static ExplorationSiteView Create(GameRoot root)
        {
            var go = new GameObject("ExplorationSites");
            var v = go.AddComponent<ExplorationSiteView>();
            v._root = root;
            return v;
        }

        /// <summary>Tests: sites currently built in the world.</summary>
        public int BuiltCount => _built.Count;

        private void Update()
        {
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f || _root == null || _root.Session == null)
            {
                return;
            }

            _timer = 0.5f;
            var s = _root.Session;
            foreach (var site in s.Exploration.Sites)
            {
                bool heard = false;
                foreach (var sig in s.Exploration.Signals)
                {
                    heard |= sig.SiteId == site.Id && s.GetSignalStatus(sig.Id) != SignalStatus.NotHeard;
                }

                bool want = heard && s.FindSector(site.SectorId) == _root.CurrentSector;
                bool has = _built.TryGetValue(site.Id, out var go) && go != null;
                if (want && !has)
                {
                    _built[site.Id] = Build(site);
                }
                else if (!want && has)
                {
                    Destroy(go);
                    _built.Remove(site.Id);
                }
            }

            // lights follow the restored system (power alone leaves the hulk dark)
            foreach (var l in _lights)
            {
                if (l != null)
                {
                    var siteId = l.transform.parent != null ? l.transform.parent.name : null;
                    l.enabled = siteId != null && (s.GetSiteSystems(siteId) & SiteSystems.Lights) != 0;
                }
            }

            // full pass C: the walkable pod follows its systems too (emergency red on power, air on pressure)
            foreach (var p in _pods)
            {
                if (p.Root == null)
                {
                    continue;
                }

                var sys = s.GetSiteSystems(p.SiteId);
                bool power = (sys & SiteSystems.Power) != 0, lights = (sys & SiteSystems.Lights) != 0;
                foreach (var e in p.Emergency)
                {
                    if (e != null)
                    {
                        e.enabled = power && !lights;
                    }
                }

                foreach (var c in p.Cabin)
                {
                    if (c != null)
                    {
                        c.enabled = lights;
                    }
                }

                if (p.Air != null)
                {
                    p.Air.enabled = (sys & SiteSystems.Pressure) != 0;
                }
            }

            _pods.RemoveAll(p => p.Root == null);
        }

        /// <summary>A walkable derelict pod: its lights and air, switched from the session's site systems.</summary>
        public sealed class PodState
        {
            public string SiteId;
            public GameObject Root;
            public readonly List<Light> Emergency = new List<Light>();
            public readonly List<Light> Cabin = new List<Light>();
            public OxygenZone Air;
        }

        private readonly List<PodState> _pods = new List<PodState>();

        /// <summary>Tests and capture tools: the pod of a site, or null.</summary>
        public PodState Pod(string siteId) => _pods.Find(p => p.SiteId == siteId && p.Root != null);

        /// <summary>Art role of the derelict hulk of an exploration site (optional; placeholder primitives without it).</summary>
        public const string HulkRole = "site:hulk";

        private GameObject Build(SiteDefinition site)
        {
            var root = new GameObject(site.Id);
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(site.X, site.Y, site.Z);
            root.transform.rotation = Quaternion.Euler(12f, 35f, 8f); // adrift
            if (site.Kind == SiteKind.EscapePod)
            {
                _pods.Add(ExplorationPodBuilder.Build(site, root.transform));
                return root;
            }

            // placeholder hulk: a dented cylinder with an open hatch ring (PLACEHOLDER, not final art)
            var hull = Primitive(PrimitiveType.Capsule, root.transform, "Placeholder_Hull", new Vector3(0f, 0f, 0f), new Vector3(2.2f, 1.7f, 2.2f), new Color(0.45f, 0.42f, 0.38f));
            hull.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var ring = Primitive(PrimitiveType.Cylinder, root.transform, "Placeholder_HatchRing", new Vector3(0f, 0f, 1.75f), new Vector3(1.1f, 0.06f, 1.1f), new Color(0.85f, 0.45f, 0.1f));
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // full pass B: a ready-made derelict (external overlay role "site:hulk") replaces the placeholder's look;
            // the placeholder keeps its colliders, the repair panels and finds stay where they are
            var art = ArtLibrary.Active;
            if (art != null && art.Find(HulkRole) != null)
            {
                ArtDressing.AddModel(root.transform, art, HulkRole, Vector3.zero, Quaternion.identity, true).name = "Hulk";
                hull.GetComponent<Renderer>().enabled = false;
                ring.GetComponent<Renderer>().enabled = false;
            }

            int i = 0;
            foreach (var repair in site.Repairs)
            {
                var panel = Primitive(PrimitiveType.Cube, root.transform, "Repair_" + repair.System, new Vector3(-0.55f + 0.55f * i, 0.85f, 1.2f), new Vector3(0.35f, 0.25f, 0.08f), new Color(0.2f, 0.25f, 0.3f));
                panel.AddComponent<SiteInteractable>().Setup(site.Id, repair.System, null);
                i++;
            }

            i = 0;
            foreach (var find in site.Finds)
            {
                var item = Primitive(PrimitiveType.Cube, root.transform, "Find_" + find.Id, new Vector3(-0.4f + 0.8f * i, -0.6f, 1.3f), find.StoryItem ? new Vector3(0.22f, 0.04f, 0.3f) : new Vector3(0.45f, 0.6f, 0.3f),
                    find.StoryItem ? new Color(0.9f, 0.75f, 0.2f) : new Color(0.3f, 0.35f, 0.32f));
                item.AddComponent<SiteInteractable>().Setup(site.Id, SiteSystems.None, find.Id);
                i++;
            }

            var lightGo = new GameObject("EmergencyLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.6f, 0.6f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 6f;
            light.intensity = 2.5f;
            light.color = new Color(1f, 0.55f, 0.35f);
            light.enabled = false;
            _lights.Add(light);
            lightGo.transform.SetParent(root.transform, true);
            lightGo.name = "EmergencyLight";
            // the light's parent is the site root (its name is the site id)
            return root;
        }

        private static GameObject Primitive(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null && ArtLibrary.Active != null && ArtLibrary.Active.Atlas != null)
            {
                r.sharedMaterial = ArtLibrary.Active.Atlas; // the project's own lit material (a primitive's default may be stripped)
            }

            if (r != null)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", color);
                r.SetPropertyBlock(block);
            }

            return go;
        }
    }

    /// <summary>M22: one interaction point of a site (a system to repair, or a find to take).</summary>
    public sealed class SiteInteractable : MonoBehaviour, IInteractable
    {
        public string SiteId { get; private set; }
        public SiteSystems System { get; private set; }
        public string FindId { get; private set; }

        public void Setup(string site, SiteSystems system, string find)
        {
            SiteId = site;
            System = system;
            FindId = find;
        }

        public bool CanInteract(GameRoot root)
        {
            var s = root != null ? root.Session : null;
            if (s == null || !s.IsSiteFound(SiteId))
            {
                return false;
            }

            return FindId != null ? !s.IsFindTaken(FindId) : (s.GetSiteSystems(SiteId) & System) == 0;
        }

        public string GetPrompt(GameRoot root)
        {
            var s = root.Session;
            if (FindId != null)
            {
                var site = s.Exploration.FindSite(SiteId);
                var find = site?.Finds.Find(f => f.Id == FindId);
                bool sealedOff = find != null && (s.GetSiteSystems(SiteId) & find.Needs) != find.Needs;
                return sealedOff ? UiText.SiteFindSealed(find) : UiText.SiteTakePrompt(find);
            }

            var check = s.CheckRepair(SiteId, System);
            return check == SiteOutcome.Ok ? UiText.SiteRepairPrompt(System) : UiText.SiteRepairBlocked(System, check);
        }

        public void Interact(GameRoot root)
        {
            var s = root.Session;
            var outcome = FindId != null ? s.TryTakeFind(SiteId, FindId) : s.TryRepair(SiteId, System);
            root.OnSiteInteraction(outcome, FindId, System);
        }
    }
}
