namespace ATC.Presentation
{
    internal sealed class TrainingLesson
    {
        internal enum Step { Select, Vector, Separation, Direct, Intercept, Approach, Landing }
        public Step Current { get; private set; } = Step.Select;
        public bool CanPause => Current == Step.Intercept || Current == Step.Landing;

        public string Prompt => Current switch
        {
            Step.Select => "Select GULF21 on the radar or in the flight strips.",
            Step.Vector => "Enter heading 180°, altitude 3,000 ft, and speed 180 kt. Select Issue vector.",
            Step.Separation => "Which is enough if two aircraft are level at the same altitude?",
            Step.Direct => "Click HARBX, the 12 NM fix north of runway 18, or use its Direct to button.",
            Step.Intercept => "Watch the current values converge on the assigned values. The lesson will pause inside HARBX.",
            Step.Approach => "GULF21 is inside the approach gate. Select Clear approach to start automatic final guidance.",
            _ => "Watch the aircraft align, descend, and slow for landing on runway 18."
        };

        public void Advance() => Current++;
    }
}
