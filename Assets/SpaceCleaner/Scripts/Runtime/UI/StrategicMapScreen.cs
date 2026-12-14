using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M12: the interactive map of the strategic holo table. The left part shows the table's real hologram (Earth,
    /// orbits, sectors) through its own camera: drag to rotate, wheel to zoom, click a sector to select it. The right
    /// panel lists the real data of the selected sector (cleaning, debris left, wrecks, hazards, access and what opens
    /// it, research signals without positions) and sets it as the capsule's destination. Esc or the button closes it.
    /// </summary>
    public sealed class StrategicMapScreen : MonoBehaviour
    {
        private GameRoot _root;
        private Canvas _canvas;
        private RectTransform _viewport;
        private RawImage _image;
        private RenderTexture _rt;
        private readonly List<Text> _labels = new List<Text>();
        private Text _shipLabel, _earthLabel;
        private Text _title, _hint, _legend;
        private Text _sectorName, _sectorState, _current;
        private readonly List<(Text key, Text value)> _rows = new List<(Text, Text)>();
        private UiKit.UiButton _assign, _close, _vesselButton;
        private Text _recommend;
        private FrameGraphic _viewFrame;

        private float _yaw = 20f, _pitch = 30f, _distance = 2.35f;
        private int _selected = -1;
        private float _refresh;
        private bool _wasOpen;

        public int Selected => _selected;

        public static StrategicMapScreen Create(GameRoot root, Transform parent)
        {
            var go = new GameObject("StrategicMapScreen");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<StrategicMapScreen>();
            s.Build(root);
            return s;
        }

        private void Build(GameRoot root)
        {
            _root = root;
            UiTheme.Ensure();
            _canvas = UiKit.ScreenCanvas("MapCanvas", transform, 30);
            var all = UiKit.Rect("Root", _canvas.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Stretch(all);
            UiKit.Fill(all, new Color(0.01f, 0.02f, 0.035f, 0.86f), raycast: true);
            all = UiKit.Band(all); // ≤ 21:9 in the middle of 32:9 screens; the backdrop stays full-screen

            _title = UiKit.Label(all, "Title", 30, HudPalette.OffWhite, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(70f, -44f), new Vector2(1100f, 40f), bold: true);
            UiKit.Icon(all, "TitleIcon", HudIcon.Map, new Vector2(0f, 1f), new Vector2(46f, -44f), 26f, HudPalette.EmissiveCyan);
            _hint = UiKit.Label(all, "Hint", 16, HudPalette.Neutral, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(46f, 36f), new Vector2(1300f, 24f));

            _viewport = UiKit.Rect("Viewport", all, new Vector2(0.03f, 0.1f), new Vector2(0.63f, 0.9f), Vector2.zero, Vector2.zero);
            _viewport.offsetMin = _viewport.offsetMax = Vector2.zero;
            _image = _viewport.gameObject.AddComponent<RawImage>();
            _image.color = Color.white;
            _image.raycastTarget = true;
            var input = _viewport.gameObject.AddComponent<MapViewportInput>();
            input.Screen = this;
            var frameRt = UiKit.Rect("Frame", _viewport, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Stretch(frameRt, -6f);
            _viewFrame = UiKit.Frame(frameRt, HudPalette.WithAlpha(HudPalette.EmissiveCyan, 0.45f), 0f, 14f, 1.4f);
            _legend = UiKit.Label(_viewport, "Legend", 16, HudPalette.Neutral, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 22f), new Vector2(700f, 22f));
            _earthLabel = MapLabel("Earth");
            _shipLabel = MapLabel("Ship");

            var panel = UiKit.Rect("Panel", all, new Vector2(0.66f, 0.1f), new Vector2(0.97f, 0.9f), Vector2.zero, Vector2.zero);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            UiKit.Frame(panel, HudPalette.WithAlpha(HudPalette.OffWhite, 0.35f), 0.78f, 14f, 1.3f);
            _sectorName = UiKit.Label(panel, "Name", 30, HudPalette.OffWhite, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -28f), new Vector2(520f, 40f), bold: true, wrap: true);
            _sectorState = UiKit.Label(panel, "State", 18, HudPalette.EmissiveCyan, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, -76f), new Vector2(520f, 24f));
            for (int i = 0; i < 7; i++)
            {
                float y = -124f - i * 62f;
                var k = UiKit.Label(panel, "Key" + i, 15, HudPalette.Neutral, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y), new Vector2(520f, 20f), bold: true);
                var v = UiKit.Label(panel, "Value" + i, 19, HudPalette.OffWhite, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - 22f), new Vector2(520f, 40f), wrap: true);
                _rows.Add((k, v));
            }

            _current = UiKit.Label(panel, "Current", 17, HudPalette.WarmAmber, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 150f), new Vector2(520f, 46f), bold: true, wrap: true);
            _recommend = UiKit.Label(panel, "Recommend", 16, HudPalette.EmissiveCyan, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 204f), new Vector2(520f, 46f), wrap: true);
            _vesselButton = UiKit.Button(panel, "Vessel", "", new Vector2(0.5f, 0f), new Vector2(0f, 270f), new Vector2(420f, 40f), HudPalette.EmissiveCyan, AssignVessel, 17);
            _assign = UiKit.Button(panel, "Assign", "", new Vector2(0.5f, 0f), new Vector2(0f, 96f), new Vector2(420f, 52f), HudPalette.SafetyOrange, Assign, 21);
            _close = UiKit.Button(panel, "Close", "", new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(420f, 44f), HudPalette.Neutral, () => _root.SetMapOpen(false), 18);
            Show(false);
        }

        private Text MapLabel(string name)
        {
            var t = UiKit.Label(_viewport, name, 17, HudPalette.OffWhite, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320f, 24f), bold: true);
            t.rectTransform.pivot = new Vector2(0f, 0.5f);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0.02f, 0.05f, 0.9f);
            return t;
        }

        private HoloMapView Map => _root != null && _root.Facilities != null ? _root.Facilities.Map : null;

        private void Update()
        {
            bool open = _root != null && _root.MapOpen && _root.Session != null && Map != null;
            if (open != _wasOpen)
            {
                _wasOpen = open;
                if (open)
                {
                    Open();
                }
                else
                {
                    Close();
                }
            }

            if (!open)
            {
                return;
            }

            EnsureTexture(Map); // the window or the resolution may change while the map is open
            PlaceCamera();
            UpdateLabels();
            if ((_refresh -= Time.unscaledDeltaTime) <= 0f)
            {
                _refresh = 0.2f;
                UpdatePanel();
            }
        }

        private void Open()
        {
            UiKit.EnsureEventSystem();
            Show(true);
            var s = _root.Session;
            _selected = s.DestinationSector >= 0 ? s.DestinationSector : Mathf.Max(0, _root.CapsulePlace);
            var map = Map;
            map.AutoSpin = false;
            map.SetYaw(0f);
            Canvas.ForceUpdateCanvases();
            EnsureTexture(map);
            map.MapCamera.enabled = true;
            _title.text = UiText.MapTitle;
            _hint.text = UiText.MapHint;
            _legend.text = UiText.MapLegend;
            _earthLabel.text = UiText.MapEarth;
            _shipLabel.text = UiText.MapShip;
            _close.Text.text = UiText.MapClose;
            _refresh = 0f;
        }

        /// <summary>The map texture always matches the on-screen size and shape of the map window (no squashed Earth).</summary>
        private void EnsureTexture(HoloMapView map)
        {
            var size = _viewport.rect.size * _canvas.scaleFactor;
            int w = Mathf.Clamp(Mathf.RoundToInt(size.x), 256, 4096);
            int h = Mathf.Clamp(Mathf.RoundToInt(size.y), 256, 4096);
            if (_rt != null && Mathf.Abs(_rt.width - w) <= 2 && Mathf.Abs(_rt.height - h) <= 2)
            {
                return;
            }

            if (_rt != null)
            {
                map.MapCamera.targetTexture = null;
                _rt.Release();
                Destroy(_rt);
            }

            _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "StrategicMapRT", antiAliasing = 4 };
            map.MapCamera.targetTexture = _rt;
            map.MapCamera.aspect = (float)w / h;
            _image.texture = _rt;
        }

        private void Show(bool on)
        {
            _canvas.enabled = on;
            _canvas.GetComponent<GraphicRaycaster>().enabled = on;
        }

        private void Close()
        {
            Show(false);
            var map = Map;
            if (map != null)
            {
                map.AutoSpin = true;
                map.MapCamera.enabled = false;
                map.MapCamera.targetTexture = null;
            }

            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
                _rt = null;
            }
        }

        private void OnDestroy()
        {
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
            }
        }

        private void PlaceCamera()
        {
            var map = Map;
            var cam = map.MapCamera;
            var centre = map.transform.position;
            var rot = Quaternion.Euler(_pitch, _yaw, 0f);
            cam.transform.position = centre + rot * new Vector3(0f, 0f, -_distance);
            cam.transform.rotation = Quaternion.LookRotation(centre - cam.transform.position, Vector3.up);
        }

        // ---------------------------------------------------------------- input (from MapViewportInput)

        public void Drag(Vector2 delta)
        {
            _yaw += delta.x * 0.25f;
            _pitch = Mathf.Clamp(_pitch - delta.y * 0.2f, 6f, 75f);
        }

        public void Zoom(float wheel)
        {
            _distance = Mathf.Clamp(_distance * (wheel > 0f ? 0.9f : 1.1f), 1.2f, 3.8f);
        }

        public void Click(Vector2 screenPos)
        {
            var map = Map;
            if (map == null)
            {
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, screenPos, null, out var local))
            {
                return;
            }

            int best = -1;
            float bestDist = 46f;
            foreach (var n in map.Nodes)
            {
                if (!ToViewport(n.Marker.position, out var p))
                {
                    continue;
                }

                float d = Vector2.Distance(p, local);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = n.Sector;
                }
            }

            if (best >= 0)
            {
                Select(best);
            }
        }

        /// <summary>Selects a sector (tests, the capture tool and clicks).</summary>
        public void Select(int sector)
        {
            if (_root.Session != null && _root.Session.IsValidSector(sector) && sector != _selected)
            {
                _selected = sector;
                _refresh = 0f;
                _root.PlaySound(SfxKind.Click, 1f);
            }
        }

        private void AssignVessel()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null || _selected < 0)
            {
                return;
            }

            var outcome = s.TryAssignVessel(_selected, s.DefaultWorkCenter(_selected));
            _root.PostMessage(outcome == EquipmentOutcome.Ok ? UiText.VesselAssigned(s.GetSectorName(_selected)) : UiText.EquipmentOutcomeText(outcome), outcome != EquipmentOutcome.Ok, 3f);
            _root.PlaySound(outcome == EquipmentOutcome.Ok ? SfxKind.Click : SfxKind.Denied);
        }

        private void Assign()
        {
            if (_selected >= 0)
            {
                _root.SetDestination(_selected);
                _refresh = 0f;
            }
        }

        private bool ToViewport(Vector3 world, out Vector2 local)
        {
            var cam = Map.MapCamera;
            var vp = cam.WorldToViewportPoint(world);
            var r = _viewport.rect;
            local = new Vector2((vp.x - 0.5f) * r.width, (vp.y - 0.5f) * r.height);
            return vp.z > 0f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f;
        }

        // ---------------------------------------------------------------- per frame

        private void UpdateLabels()
        {
            var map = Map;
            var s = _root.Session;
            while (_labels.Count < map.Nodes.Count)
            {
                _labels.Add(MapLabel("Sector" + _labels.Count));
            }

            for (int i = 0; i < _labels.Count; i++)
            {
                var t = _labels[i];
                if (i >= map.Nodes.Count || !ToViewport(map.Nodes[i].Marker.position, out var p))
                {
                    t.enabled = false;
                    continue;
                }

                int k = map.Nodes[i].Sector;
                t.enabled = true;
                t.rectTransform.anchoredPosition = p + new Vector2(18f, 10f);
                bool open = s.IsSectorUnlocked(k);
                bool dest = s.DestinationSector == k;
                bool sel = _selected == k;
                if (_refresh <= 0.001f || t.text.Length == 0)
                {
                    t.text = (dest ? "◆ " : open ? "● " : "○ ") + s.GetSectorName(k) + "  " + UiText.PercentAdaptive(s.GetSectorCleanedFraction(k));
                }

                t.color = sel ? HudPalette.OffWhite : dest ? HudPalette.SafetyOrange : open ? HudPalette.EmissiveCyan : HudPalette.WithAlpha(HudPalette.OffWhite, 0.45f);
                t.fontSize = sel ? 20 : 17;
            }

            _earthLabel.enabled = ToViewport(map.transform.position + Vector3.down * HoloMapView.EarthRadius * 1.25f, out var e);
            _earthLabel.rectTransform.anchoredPosition = e + new Vector2(-30f, -14f);
            _shipLabel.enabled = ToViewport(map.ShipMarker.position, out var sp);
            _shipLabel.rectTransform.anchoredPosition = sp + new Vector2(14f, -12f);
            _shipLabel.color = HudPalette.WarmAmber;
        }

        private void UpdatePanel()
        {
            var s = _root.Session;
            int k = Mathf.Clamp(_selected, 0, s.SectorCount - 1);
            bool open = s.IsSectorUnlocked(k);
            var layout = s.GetSectorLayout(k);
            _sectorName.text = s.GetSectorName(k);
            string state = open ? UiText.MapOpen : UiText.MapLockedButton;
            if (_root.CapsulePlace == k)
            {
                state += "  ·  " + UiText.MapCapsuleHere;
            }

            if (s.DestinationSector == k)
            {
                state += "  ·  " + UiText.MapAssigned;
            }

            _sectorState.text = state.ToUpperInvariant();
            _sectorState.color = s.DestinationSector == k ? HudPalette.SafetyOrange : open ? HudPalette.EmissiveCyan : HudPalette.WarningRed;

            long total = s.GetSectorTotalUnits(k);
            long left = total - s.GetSectorRecycledUnits(k);
            var (_, wrecks) = s.GetSectorWrecks(k);
            int wrecksLeft = wrecks - s.DestroyedWreckCountIn(k);
            int sources = s.RemainingSourcesIn(k, out int comps);
            Row(0, UiText.MapCleaned, UiText.PercentAdaptive(s.GetSectorCleanedFraction(k)));
            Row(1, UiText.MapDebrisLeft, UiText.Units(left) + "  /  " + UiText.Units(total));
            Row(2, UiText.MapWrecks, UiText.MapWrecksValue(wrecksLeft, wrecks));
            Row(3, UiText.MapHazard, UiText.HazardLevel(layout != null ? layout.Definition : null));
            Row(4, UiText.MapAccess, open ? UiText.MapOpen : UiText.NavigationLocked(s.GetSectorName(k - 1), s.GetUnlockFraction(k), s.GetSectorCleanedFraction(k - 1)));
            Row(5, UiText.MapResearch, UiText.MapResearchValue(sources, comps));
            Row(6, UiText.MapDistance, k == 0 || open ? UiText.NavigationDistance(_root.DistanceTo(k)) : UiText.MapLockedButton);

            int dest = s.DestinationSector;
            _current.text = UiText.MapCurrent + "\n" + (dest >= 0 ? s.GetSectorName(dest) : UiText.MapNoDestination);

            // M13: loadout advice for the selected sector, and the salvage vessel assignment (strategic table)
            var rec = s.RecommendedTools(k);
            var sb = new System.Text.StringBuilder(UiText.RecommendedTools).Append(" ");
            for (int i = 0; i < rec.Count; i++)
            {
                sb.Append(i > 0 ? ", " : string.Empty).Append(UiText.ToolName(rec[i]));
                if (!s.OwnsTool(rec[i]))
                {
                    sb.Append(" ").Append(UiText.MapNotOwnedMark);
                }
            }

            // M14: how many clusters the sector holds and how many are cleared (≥ 95 % recycled)
            var lay = k > 0 ? s.GetSectorLayout(k) : null;
            if (lay != null && lay.IsClustered)
            {
                int clusters = 0, cleared = 0;
                foreach (var c in lay.Clusters)
                {
                    if (c.Shape == ClusterShape.FineField)
                    {
                        continue;
                    }

                    clusters++;
                    cleared += s.ClusterCleanedFraction(k, c.Index) >= 0.95 ? 1 : 0;
                }

                sb.Append('\n').Append(UiText.ClusterSummary(clusters, cleared));
            }

            _recommend.text = sb.ToString();
            bool vessel = s.Vessel != null;
            _vesselButton.Rect.gameObject.SetActive(vessel && open);
            if (vessel && open)
            {
                bool here = s.Vessel.Sector == k && s.Vessel.Status != VesselStatus.Docked;
                _vesselButton.Text.text = here ? UiText.AutoVessel + ": " + UiText.VesselStatusName(s.Vessel.Status) : UiText.VesselAssignHere;
                _vesselButton.Interactable = !here;
            }
            bool assigned = dest == k;
            _assign.Text.text = !open ? UiText.MapLockedButton : assigned ? UiText.MapAssigned : UiText.MapSelect;
            _assign.Interactable = open && !assigned;
            _assign.Frame.Tone = open && !assigned ? HudPalette.SafetyOrange : HudPalette.Neutral;
        }

        private void Row(int i, string key, string value)
        {
            _rows[i].key.enabled = _rows[i].value.enabled = true;
            _rows[i].key.text = key.ToUpperInvariant();
            _rows[i].value.text = value;
        }
    }

    /// <summary>Forwards drag / wheel / click on the map image to the screen.</summary>
    public sealed class MapViewportInput : MonoBehaviour, IDragHandler, IScrollHandler, IPointerClickHandler
    {
        public StrategicMapScreen Screen;
        private bool _dragged;

        public void OnDrag(PointerEventData e)
        {
            _dragged = true;
            Screen.Drag(e.delta);
        }

        public void OnScroll(PointerEventData e) => Screen.Zoom(e.scrollDelta.y);

        public void OnPointerClick(PointerEventData e)
        {
            if (!_dragged && e.button == PointerEventData.InputButton.Left)
            {
                Screen.Click(e.position);
            }

            _dragged = false;
        }
    }
}
