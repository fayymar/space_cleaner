using Unity.Profiling;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M9: cheap performance counters for the debug panel (F1) and the PlayMode performance check:
    /// average and worst frame time over the last 300 frames, and managed memory allocated per frame
    /// (the "GC Allocated In Frame" counter works in the Editor and development builds only).
    /// Created at runtime by <see cref="GameRoot"/>.
    /// </summary>
    public sealed class PerfMonitor : MonoBehaviour
    {
        private const int Window = 300;

        private readonly float[] _frameMs = new float[Window];
        private readonly long[] _gcBytes = new long[Window];
        private int _count;
        private int _next;
        private ProfilerRecorder _gcRecorder;

        /// <summary>Frames measured so far (up to the window size).</summary>
        public int Samples => _count;

        public float AverageMs { get; private set; }

        public float WorstMs { get; private set; }

        /// <summary>Average managed allocation per frame in bytes, or -1 when the counter is unavailable.</summary>
        public long AverageGcBytes { get; private set; } = -1;

        public float AverageFps => AverageMs > 0f ? 1000f / AverageMs : 0f;

        public void ResetStats()
        {
            _count = 0;
            _next = 0;
            AverageMs = 0f;
            WorstMs = 0f;
            AverageGcBytes = -1;
        }

        private void OnEnable()
        {
            _gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        }

        private void OnDisable()
        {
            _gcRecorder.Dispose();
        }

        private void Update()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            if (ms <= 0f || Time.frameCount < 3)
            {
                return; // the first frames include loading
            }

            _frameMs[_next] = ms;
            _gcBytes[_next] = _gcRecorder.Valid ? _gcRecorder.LastValue : -1;
            _next = (_next + 1) % Window;
            _count = Mathf.Min(_count + 1, Window);

            float sum = 0f, worst = 0f;
            long gc = 0;
            bool gcValid = true;
            for (int i = 0; i < _count; i++)
            {
                sum += _frameMs[i];
                worst = Mathf.Max(worst, _frameMs[i]);
                gcValid &= _gcBytes[i] >= 0;
                gc += _gcBytes[i];
            }

            AverageMs = sum / _count;
            WorstMs = worst;
            AverageGcBytes = gcValid ? gc / _count : -1;
        }

        /// <summary>One line for the debug panel and test logs.</summary>
        public string Describe()
            => "FPS " + Mathf.RoundToInt(AverageFps) + " (avg " + AverageMs.ToString("0.0") + " ms, worst " + WorstMs.ToString("0.0") + " ms, "
               + _count + " frames)   GC/frame " + (AverageGcBytes >= 0 ? (AverageGcBytes / 1024f).ToString("0.0") + " KB" : "n/a");
    }
}
