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
        public double MoveStepSeconds;        // time between two cursor positions of an eased move
        public double MoveSettleMs;           // pause after the last cursor position of a move
        public double ScrollSettleMs;         // pause after a scroll step
        public double LaunchSettleMs;         // pause after the app window is up and in front
        public double PreviewHoldSeconds;     // how long a print preview stays up when nothing is said about it
        public double HoverOverSeconds;       // how long the cursor rests on something the narration points at

        // Narration
        public int TtsRate;                   // System.Speech rate, -10..10
        public double EstimateWordsPerSecond; // no-voice estimate of a line: words / this + EstimateExtraSeconds
        public double EstimateExtraSeconds;
        public double AudioTimeoutSlackSeconds; // an audio wait that takes longer than duration + this is an error

        // Waits
        public double WaitTimeoutSeconds;
        public double ForegroundGraceSeconds;
        public double ShortWaitSeconds;       // a toggle, a tab or a typed value must show within this
        public double DialogWaitSeconds;      // a message box or small dialog must appear or close within this
        public double WindowWaitSeconds;      // a window must open, close or be restored within this
        public double LongWaitSeconds;        // a fresh tab or a new order must be ready within this
        public double LaunchWaitSeconds;      // the app's first window after Process.Start
        public double RecorderStartSeconds;   // ffmpeg must report its first frame within this
        public double RecorderStopSeconds;    // ffmpeg may take this long to finish the file after q
        public int PollMs;                    // polling interval while waiting for a window or control
        public int ForegroundPollMs;
        public int DialogPollMs;
        public double DialogGraceSeconds;     // a dialog that is closing may still be listed for this long
        public double OptionalDialogWaitSeconds; // how long to wait for a dialog that may or may not appear (the PIN prompt)
        public double TypeSettleSeconds;      // how long a typed text may take to show in its box
        public double AssertWaitSeconds;      // how long an assertion keeps re-reading the screen before it fails
        public double ProcessExitSeconds;     // wait for the app to exit after Exit / Yes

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
                MoveStepSeconds = 0.008,
                MoveSettleMs = 15,
                ScrollSettleMs = 150,
                LaunchSettleMs = 300,
                HoverOverSeconds = 0.8,
                PreviewHoldSeconds = 2.0,
                TtsRate = -1,
                EstimateWordsPerSecond = 2.5,
                EstimateExtraSeconds = 0.4,
                AudioTimeoutSlackSeconds = 10,
                WaitTimeoutSeconds = 20,
                ForegroundGraceSeconds = 2.0,
                ShortWaitSeconds = 3,
                DialogWaitSeconds = 5,
                WindowWaitSeconds = 8,
                LongWaitSeconds = 10,
                LaunchWaitSeconds = 45,
                RecorderStartSeconds = 15,
                RecorderStopSeconds = 60,
                PollMs = 50,
                ForegroundPollMs = 40,
                DialogPollMs = 60,
                DialogGraceSeconds = 0.6,
                OptionalDialogWaitSeconds = 1.5,
                TypeSettleSeconds = 1.0,
                AssertWaitSeconds = 4,
                ProcessExitSeconds = 15,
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
                MoveStepSeconds = 0.008,
                MoveSettleMs = 15,
                ScrollSettleMs = 150,
                LaunchSettleMs = 300,
                HoverOverSeconds = 0.1,
                PreviewHoldSeconds = 0.2,
                TtsRate = -1,
                EstimateWordsPerSecond = 2.5,
                EstimateExtraSeconds = 0.4,
                AudioTimeoutSlackSeconds = 10,
                WaitTimeoutSeconds = 20,
                ForegroundGraceSeconds = 2.0,
                ShortWaitSeconds = 3,
                DialogWaitSeconds = 5,
                WindowWaitSeconds = 8,
                LongWaitSeconds = 10,
                LaunchWaitSeconds = 45,
                RecorderStartSeconds = 15,
                RecorderStopSeconds = 60,
                PollMs = 50,
                ForegroundPollMs = 40,
                DialogPollMs = 60,
                DialogGraceSeconds = 0.6,
                OptionalDialogWaitSeconds = 1.5,
                TypeSettleSeconds = 1.0,
                AssertWaitSeconds = 4,
                ProcessExitSeconds = 15,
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
