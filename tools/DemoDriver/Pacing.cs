using System;

namespace DemoDriver
{
    /// <summary>
    /// Every timing number of the driver lives here so the pace can be tuned in one place.
    /// Full pace is the recorded demo; Fast is for dry runs and the unrecorded seed pass.
    /// </summary>
    internal sealed class Pacing
    {
        /// <summary>True for the fast (dry-run / seed) profile.</summary>
        public bool IsFast;

        // Mouse
        public double MoveMinSeconds;     // shortest eased mouse move
        public double MoveMaxSeconds;     // longest eased mouse move
        public double MovePixelsPerSecond; // distance that maps onto the min..max range
        public double HoverBeforeClickSeconds;
        public double ClickHoldMs;        // button down duration
        public double DoubleClickGapMs;

        // Keyboard
        public double TypeMsPerChar;
        public double KeyHoldMs;

        // Rhythm
        public double HoldAfterResultSeconds; // after every visible result, before the next action
        public double GapAfterLineSeconds;    // after each narration line (0.4-0.6 s at full pace)
        public double MaxDeadAirSeconds;      // longest stretch with neither narration nor motion
        public double PostActionSettleSeconds; // small settle after an action so the app can repaint

        // Narration
        public int TtsRate;                   // System.Speech rate, -10..10
        public double StubMsPerChar;          // narration stub: pretend duration per character

        // Waits
        public double WaitTimeoutSeconds;
        public double ForegroundGraceSeconds;

        public static Pacing Full()
        {
            return new Pacing
            {
                IsFast = false,
                MoveMinSeconds = 0.35,
                MoveMaxSeconds = 0.8,
                MovePixelsPerSecond = 1500,
                HoverBeforeClickSeconds = 0.15,
                ClickHoldMs = 60,
                DoubleClickGapMs = 90,
                TypeMsPerChar = 70,
                KeyHoldMs = 40,
                HoldAfterResultSeconds = 1.2,
                GapAfterLineSeconds = 0.5,
                MaxDeadAirSeconds = 2.5,
                PostActionSettleSeconds = 0.12,
                TtsRate = -1,
                StubMsPerChar = 62,
                WaitTimeoutSeconds = 20,
                ForegroundGraceSeconds = 2.0,
            };
        }

        public static Pacing Fast()
        {
            return new Pacing
            {
                IsFast = true,
                MoveMinSeconds = 0.05,
                MoveMaxSeconds = 0.12,
                MovePixelsPerSecond = 6000,
                HoverBeforeClickSeconds = 0.02,
                ClickHoldMs = 20,
                DoubleClickGapMs = 40,
                TypeMsPerChar = 12,
                KeyHoldMs = 10,
                HoldAfterResultSeconds = 0.05,
                GapAfterLineSeconds = 0.0,
                MaxDeadAirSeconds = 2.5,
                PostActionSettleSeconds = 0.05,
                TtsRate = -1,
                StubMsPerChar = 0.5,
                WaitTimeoutSeconds = 20,
                ForegroundGraceSeconds = 2.0,
            };
        }

        public TimeSpan Seconds(double s)
        {
            return TimeSpan.FromSeconds(s);
        }

        /// <summary>Eased mouse-move duration for a distance in pixels.</summary>
        public double MoveSeconds(double distancePixels)
        {
            double t = MoveMinSeconds + (MoveMaxSeconds - MoveMinSeconds) * Math.Min(1.0, distancePixels / MovePixelsPerSecond);
            return Math.Max(MoveMinSeconds, Math.Min(MoveMaxSeconds, t));
        }
    }
}
