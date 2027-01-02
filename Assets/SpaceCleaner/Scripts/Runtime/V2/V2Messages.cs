using System.Collections.Generic;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>Short on-screen notices (top right, at most two at once, the same text merges instead of stacking).</summary>
    public sealed class V2Messages
    {
        public const int MaxVisible = 2;

        public sealed class Entry
        {
            public string Text;
            public bool Important;
            public float Left;
            public int Count = 1;
        }

        private readonly List<Entry> _queue = new List<Entry>();
        public IReadOnlyList<Entry> All => _queue;

        public void Post(string text, bool important, float seconds = 4.5f)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            foreach (var e in _queue)
            {
                if (e.Text == text)
                {
                    e.Left = seconds;
                    e.Count++;
                    return;
                }
            }

            _queue.Add(new Entry { Text = text, Important = important, Left = seconds });
        }

        /// <summary>Takes a notice back that no longer holds, shown or still waiting.</summary>
        public void Remove(string text) => _queue.RemoveAll(e => e.Text == text);

        public void Tick(float dt)
        {
            int visible = 0;
            for (int i = 0; i < _queue.Count; i++)
            {
                if (visible >= MaxVisible)
                {
                    break;
                }

                visible++;
                _queue[i].Left -= dt;
                if (_queue[i].Left <= 0f)
                {
                    _queue.RemoveAt(i--);
                    visible--;
                }
            }
        }
    }
}
