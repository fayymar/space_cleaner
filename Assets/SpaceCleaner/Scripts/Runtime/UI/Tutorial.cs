namespace SpaceCleaner.Gameplay
{
    /// <summary>A12: steps of the short first-time tutorial, in order.</summary>
    public enum TutorialStep
    {
        Look = 0,
        ExitCapsule = 1,
        Fly = 2,
        Collect = 3,
        Recycle = 4,
        Done = 5,
    }

    /// <summary>
    /// A12: the short first-time tutorial (replaces the permanent controls text). One line at a time, each step
    /// completes when the player actually does it. Progress is a bit mask stored with the settings (per computer,
    /// not in the save, so old saves are untouched). Pure logic, tested in EditMode.
    /// </summary>
    public sealed class TutorialTracker
    {
        public struct Signals
        {
            public float LookDegrees;
            public bool OutsideVessels;
            public float FlownMetres;
            public bool Collected;
            public bool Recycled;
        }

        private int _done;

        public TutorialTracker(int doneMask) => _done = doneMask;

        public int DoneMask => _done;

        public bool IsDone(TutorialStep step) => (_done & (1 << (int)step)) != 0;

        /// <summary>The first step not done yet (or <see cref="TutorialStep.Done"/>).</summary>
        public TutorialStep Current
        {
            get
            {
                for (int i = 0; i < (int)TutorialStep.Done; i++)
                {
                    if ((_done & (1 << i)) == 0)
                    {
                        return (TutorialStep)i;
                    }
                }

                return TutorialStep.Done;
            }
        }

        /// <summary>Marks every step whose condition is met (later steps can complete early). True when something changed.</summary>
        public bool Update(in Signals s)
        {
            int before = _done;
            Mark(TutorialStep.Look, s.LookDegrees >= 25f);
            Mark(TutorialStep.ExitCapsule, s.OutsideVessels);
            Mark(TutorialStep.Fly, s.FlownMetres >= 6f);
            Mark(TutorialStep.Collect, s.Collected);
            Mark(TutorialStep.Recycle, s.Recycled);
            return _done != before;
        }

        public void CompleteAll() => _done = (1 << (int)TutorialStep.Done) - 1;

        private void Mark(TutorialStep step, bool condition)
        {
            if (condition)
            {
                _done |= 1 << (int)step;
            }
        }
    }
}
