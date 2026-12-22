namespace SpaceCleaner.Core.V2
{
    /// <summary>What a tool can take, independent of where it is aimed (V2.3: one rule for the hover prompt, the scanner and the tools).</summary>
    public readonly struct V2ToolReach
    {
        public readonly V2SizeClass MinSize;
        public readonly V2SizeClass MaxSize;
        public readonly bool MetalOnly;

        public V2ToolReach(V2SizeClass minSize, V2SizeClass maxSize, bool metalOnly)
        {
            MinSize = minSize;
            MaxSize = maxSize;
            MetalOnly = metalOnly;
        }
    }

    public enum V2TakeRefusal
    {
        None = 0,
        TooBig = 1,
        NotMetal = 2,
        TooSmallForGrabber = 3,
    }

    /// <summary>
    /// V2.3: the one rule for "can this tool take this object" — size limits, material (the electromagnet only pulls metal),
    /// the grabber's minimum size, and the ledger state — shared by the hover prompt, the scanner highlight, the tools and the
    /// QA bot, so they can never disagree.
    /// </summary>
    public static class V2ToolRules
    {
        public static V2TakeRefusal Refusal(in V2ToolReach reach, V2SizeClass size, bool isMetal)
        {
            if (reach.MetalOnly && !isMetal)
            {
                return V2TakeRefusal.NotMetal;
            }

            if (size < reach.MinSize)
            {
                return V2TakeRefusal.TooSmallForGrabber;
            }

            return size > reach.MaxSize ? V2TakeRefusal.TooBig : V2TakeRefusal.None;
        }

        public static bool Fits(in V2ToolReach reach, V2SizeClass size, bool isMetal) => Refusal(reach, size, isMetal) == V2TakeRefusal.None;

        /// <summary>Fit plus ledger state: only free objects in the field (not reserved by a drone, a buoy or another tool, not held).</summary>
        public static bool CanTake(in V2ToolReach reach, V2Ledger ledger, int piece) =>
            ledger.StateOf(piece) == V2PieceState.InWorld && Fits(reach, ledger.SizeOf(piece), ledger.IsMetal(piece));
    }
}
