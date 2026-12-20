// V2 runtime skeleton. NOT COMPILED and NOT RUN: written without a Unity Editor (see docs/V2_PROGRESS.md).
// The whole file is behind SPACE_CLEANER_V2_RUNTIME, which is not defined by default, so it cannot break the existing build.
// To try it: Project Settings > Player > Scripting Define Symbols > add SPACE_CLEANER_V2_RUNTIME, fix any compile errors,
// then add the component to an empty GameObject in a new scene. It does not touch legacy saves (V2 uses its own folder and file).
#if SPACE_CLEANER_V2_RUNTIME
using System.Collections.Generic;
using System.IO;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Minimal presentation layer for V2: all rules live in SpaceCleaner.Core.V2 (verified by the dotnet harness).
    /// Renders the single junk field with GPU instancing by chunk, ticks the drone fleet and the furnace, and shows a debug HUD.
    /// </summary>
    public sealed class V2RuntimeBootstrap : MonoBehaviour
    {
        [SerializeField] private Mesh debrisMesh;
        [SerializeField] private Material debrisMaterial; // must have "Enable GPU Instancing" on
        [SerializeField] private ulong seed = 1UL;
        [SerializeField] private float drawDistance = 140f;
        [SerializeField] private Transform viewer;

        private V2Game _game;
        private V2FieldLayout _field;
        private V2DroneFleet _fleet;
        private readonly Matrix4x4[] _batch = new Matrix4x4[1023];
        private float _saveTimer;
        private string SaveDir => Path.Combine(Application.persistentDataPath, "V2");

        private void Awake()
        {
            if (V2SaveStore.TryLoad(SaveDir, out var data, out _))
            {
                _game = V2Game.TryRestore(data, out string why);
                if (_game == null)
                {
                    Debug.LogWarning("V2 save refused: " + why + " (starting a new run; the file is left untouched)");
                }
            }

            _game ??= new V2Game(V2WorldConfig.Default(seed, 500));
            _field = V2FieldLayout.Build(_game.World, _game.Specs, V2FieldConfig.Default());
            _fleet = new V2DroneFleet(_game, _field);
            if (viewer == null && Camera.main != null)
            {
                viewer = Camera.main.transform;
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.25f);
            _fleet.Tick(dt);
            _game.Advance(dt);
            DrawField();
            _saveTimer += dt;
            if (_saveTimer > 30f)
            {
                _saveTimer = 0f;
                V2SaveStore.TrySave(SaveDir, _game.CaptureSave(), out _);
            }
        }

        private void DrawField()
        {
            if (debrisMesh == null || debrisMaterial == null || viewer == null)
            {
                return;
            }

            // The field is in ship space: the ship (origin) is this transform.
            Vector3 v = transform.InverseTransformPoint(viewer.position);
            int n = 0;
            _field.QuerySphere(v.x, v.y, v.z, drawDistance, id =>
            {
                if (_game.Ledger.StateOf(id) != V2PieceState.InWorld)
                {
                    return;
                }

                float r = _field.Radius[id];
                _batch[n++] = transform.localToWorldMatrix * Matrix4x4.TRS(new Vector3(_field.X[id], _field.Y[id], _field.Z[id]), Quaternion.identity, Vector3.one * (r * 2f));
                if (n == _batch.Length)
                {
                    Graphics.DrawMeshInstanced(debrisMesh, 0, debrisMaterial, _batch, n);
                    n = 0;
                }
            });
            if (n > 0)
            {
                Graphics.DrawMeshInstanced(debrisMesh, 0, debrisMaterial, _batch, n);
            }
        }

        private void OnGUI()
        {
            double t = _game.PlaySeconds;
            GUI.Label(new Rect(10, 10, 420, 120),
                "Credits: " + _game.Wallet.WholeCredits + "   (" + _game.Meter.CreditsPerMinute(t).ToString("F0") + "/min)\n" +
                "IDs: " + _game.Ledger.BurnedOriginals + " / " + _game.Ledger.OriginalCount + "   (" + _game.Meter.IdsPerMinute(t).ToString("F1") + "/min)\n" +
                "Fuel: " + (_game.Tank.Fraction * 100.0).ToString("F1") + " %\n" +
                "Drones: " + _fleet.CollectorCount + "/" + _fleet.TransporterCount + "/" + _fleet.DismantlerCount + "\n" +
                "End: " + _game.Endgame.State);
        }

        private void OnApplicationQuit()
        {
            V2SaveStore.TrySave(SaveDir, _game.CaptureSave(), out _);
        }
    }
}
#endif
