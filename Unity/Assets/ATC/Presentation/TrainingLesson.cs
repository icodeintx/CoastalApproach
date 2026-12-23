namespace ATC.Presentation
{
    internal sealed class TrainingLesson
    {
        internal enum Step { Select, Vector, Separation, Direct, Intercept, Approach, Landing }
        public Step Current { get; private set; } = Step.Select;
        public bool CanPause => Current == Step.Intercept || Current == Step.Landing;

        public string Prompt => Current switch
        {
            Step.Select => "Select GULF21 on the radar or in the flight strips. Its leader line connects the target to its tag.",
            Step.Vector => "Set altitude to 3000 and airspeed to 180. Heading is already 180°. Click Issue Altitude + Speed. Highlighted fields are the values you are sending.",
            Step.Separation => "Which is enough if two aircraft are level at the same altitude?",
            Step.Direct => "Click HARBX, the 12 NM fix north of runway 18, or use its Direct to button.",
            Step.Intercept => "Watch the current values converge on the assigned values. The lesson will pause inside HARBX.",
            Step.Approach => "GULF21 is aligned inside the approach gate. Click Clear Approach. The aircraft will follow final and land automatically.",
            _ => "Watch the aircraft align, descend, and slow for landing on runway 18."
        };

        public void Advance() => Current++;
    }
}
