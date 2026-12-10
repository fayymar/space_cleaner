using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M7: places the black boxes (story secrets) of the <see cref="StoryDirector"/> in the world.
    /// Only boxes in open sectors that are not found yet exist; there are a handful, so plain GameObjects
    /// are fine. Created at runtime by <see cref="GameRoot"/>, so older generated scenes get it too.
    /// </summary>
    public sealed class StoryView : MonoBehaviour
    {
        private const float RefreshSeconds = 1f;

        private readonly Dictionary<string, BlackBox> _boxes = new Dictionary<string, BlackBox>();
        private readonly List<string> _remove = new List<string>();
        private GameRoot _root;
        private Mesh _mesh;
        private Material _caseMaterial;
        private Material _lampMaterial;
        private Mesh _lampMesh;
        private float _timer;

        /// <summary>Black boxes currently placed in the world (tests and the debug overlay).</summary>
        public int ActiveBoxes => _boxes.Count;

        public void Bind(GameRoot root)
        {
            _root = root;
            _timer = 0f;
            Refresh();
        }

        public BlackBox FindBox(string secretId) => _boxes.TryGetValue(secretId, out var box) ? box : null;

        private void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                _timer = RefreshSeconds;
                Refresh();
            }
        }

        /// <summary>Adds boxes that became reachable and removes those that were found (or a new game started).</summary>
        public void Refresh()
        {
            var story = _root != null ? _root.Story : null;
            _remove.Clear();
            foreach (var pair in _boxes)
            {
                var secret = story?.Database.FindSecret(pair.Key);
                if (secret == null || story.IsSecretFound(pair.Key) || !story.IsSecretAvailable(secret))
                {
                    _remove.Add(pair.Key);
                }
            }

            foreach (string id in _remove)
            {
                if (_boxes[id] != null)
                {
                    Destroy(_boxes[id].gameObject);
                }

                _boxes.Remove(id);
            }

            if (story == null)
            {
                return;
            }

            foreach (var secret in story.Database.Secrets)
            {
                if (_boxes.ContainsKey(secret.Id) || story.IsSecretFound(secret.Id) || !story.IsSecretAvailable(secret))
                {
                    continue;
                }

                var p = story.SecretPosition(secret);
                _boxes[secret.Id] = CreateBox(secret.Id, new Vector3(p.X, p.Y, p.Z));
            }
        }

        private BlackBox CreateBox(string secretId, Vector3 position)
        {
            if (_mesh == null)
            {
                _mesh = ProceduralMeshes.CreateBlackBox();
                _lampMesh = ProceduralMeshes.CreateBeaconLamp();
                _caseMaterial = RuntimeMaterials.CreateLit("BlackBox_Case", new Color(1f, 0.45f, 0.08f), new Color(0.25f, 0.08f, 0f), 0.35f);
                _lampMaterial = RuntimeMaterials.CreateLit("BlackBox_Lamp", new Color(1f, 0.1f, 0.05f), new Color(4f, 0.4f, 0.2f), 0.6f);
            }

            var go = new GameObject("BlackBox_" + secretId);
            go.transform.SetParent(transform, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(17f, StableAngle(secretId), 9f);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _caseMaterial;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(1.4f, 1.1f, 1.1f); // a little larger than the case: easy to aim at
            col.isTrigger = true;

            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(go.transform, false);
            lamp.transform.localPosition = new Vector3(0f, 0.36f, 0.22f);
            lamp.transform.localScale = Vector3.one * 0.12f;
            lamp.AddComponent<MeshFilter>().sharedMesh = _lampMesh;
            lamp.AddComponent<MeshRenderer>().sharedMaterial = _lampMaterial;

            var box = go.AddComponent<BlackBox>();
            box.Init(secretId, lamp);
            return box;
        }

        private static float StableAngle(string id)
        {
            int h = 17;
            foreach (char c in id)
            {
                h = (h * 31 + c) & 0xFFFF;
            }

            return h % 360;
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }

            if (_lampMesh != null)
            {
                Destroy(_lampMesh);
            }

            if (_caseMaterial != null)
            {
                Destroy(_caseMaterial);
            }

            if (_lampMaterial != null)
            {
                Destroy(_lampMaterial);
            }
        }
    }

    /// <summary>A flight recorder floating in a sector: look at it and press E to take it (M7).</summary>
    public sealed class BlackBox : MonoBehaviour, IInteractable
    {
        private GameObject _lamp;
        private float _phase;

        public string SecretId { get; private set; }

        public void Init(string secretId, GameObject lamp)
        {
            SecretId = secretId;
            _lamp = lamp;
            _phase = Random.value;
        }

        private void Update()
        {
            transform.Rotate(0f, 6f * Time.deltaTime, 0f, Space.World);
            if (_lamp != null)
            {
                _lamp.SetActive(Mathf.Repeat(Time.time * 0.8f + _phase, 1f) < 0.25f);
            }
        }

        public bool CanInteract(GameRoot root) => root != null && root.Story != null && !root.Story.IsSecretFound(SecretId);

        public string GetPrompt(GameRoot root) => UiText.TakeBlackBox;

        public void Interact(GameRoot root) => root?.CollectBlackBox(SecretId);
    }
}
