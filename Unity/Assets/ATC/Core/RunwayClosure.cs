using System;

namespace ATC.Core
{
    public readonly struct RunwayClosure
    {
        // Match the maximum elapsed time supported by shift checkpoints.
        public const int MaximumEndSeconds = 21600;

        public int StartSeconds { get; }
        public int DurationSeconds { get; }
        public int EndSeconds => StartSeconds + DurationSeconds;
        public bool Enabled => DurationSeconds > 0;

        public RunwayClosure(int startSeconds, int durationSeconds)
        {
            if (!IsValid(startSeconds, durationSeconds))
                throw new ArgumentOutOfRangeException(nameof(durationSeconds),
                    $"Enter a nonnegative start and a positive duration. The closure must end by {MaximumEndSeconds} seconds.");

            StartSeconds = startSeconds;
            DurationSeconds = durationSeconds;
        }

        public static bool IsValid(int startSeconds, int durationSeconds) =>
            startSeconds >= 0 && durationSeconds > 0 && (long)startSeconds + durationSeconds <= MaximumEndSeconds;
    }
}
