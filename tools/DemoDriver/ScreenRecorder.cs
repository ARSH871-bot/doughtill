using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace DemoDriver
{
    /// <summary>
    /// Screen capture with ffmpeg (gdigrab, primary work area in physical pixels, 30 fps, mouse pointer drawn,
    /// near-lossless x264 ultrafast into a .mkv). The driver starts ffmpeg itself, reads the recording start from ffmpeg's
    /// first progress report (start = now - reported time) and stops it by writing "q" to its stdin (never kills it).
    /// ffmpeg's own output goes to a log file.
    /// </summary>
    internal sealed class ScreenRecorder : IDisposable
    {
        // ffmpeg prints the capture clock of the first frame on the input line: "Duration: N/A, start: 1796712297.892453".
        // That is the exact moment video time 0 was captured; the first progress report comes later (encoder start-up lag).
        private static readonly Regex InputStart = new Regex(@"Duration: N/A, start: (\d+\.\d+)", RegexOptions.Compiled);
        private static readonly Regex ProgressTime = new Regex(@"time=(\d+):(\d\d):(\d\d(?:\.\d+)?)", RegexOptions.Compiled);

        /// <summary>
        /// Hard cap on the capture (ffmpeg -t): about twice the expected full-pace capture (~435 s), so a real run never hits it
        /// but a driver that dies without sending q cannot leave ffmpeg recording the owner's screen.
        /// </summary>
        public const int MaxCaptureSeconds = 900;

        private readonly string _ffmpeg;
        private readonly string _outPath;
        private readonly string _logPath;
        private readonly Rectangle _area;
        private readonly DriverLog _log;
        private readonly Pacing _pacing;
        private Process _proc;
        private StreamWriter _ffLog;
        private readonly object _gate = new object();
        private readonly ManualResetEvent _gotTime = new ManualResetEvent(false);
        private DateTime _startUtc;
        private DateTime? _captureStartUtc;
        private bool _stopped;

        /// <summary>UTC moment of the first captured frame (valid after <see cref="Start"/>).</summary>
        public DateTime StartUtc { get { return _startUtc; } }

        public string OutPath { get { return _outPath; } }

        public ScreenRecorder(string ffmpegPath, string outPath, string logPath, Rectangle area, Pacing pacing, DriverLog log)
        {
            _ffmpeg = ffmpegPath;
            _outPath = outPath;
            _logPath = logPath;
            _area = area;
            _pacing = pacing;
            _log = log;
        }

        public static string FindFfmpeg(string given)
        {
            if (!string.IsNullOrEmpty(given)) return Path.GetFullPath(given);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string packages = Path.Combine(local, "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(packages))
            {
                foreach (string dir in Directory.GetDirectories(packages, "Gyan.FFmpeg*"))
                    foreach (string exe in Directory.GetFiles(dir, "ffmpeg.exe", SearchOption.AllDirectories))
                        return exe;
            }
            foreach (string p in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(';'))
            {
                try
                {
                    string exe = Path.Combine(p.Trim(), "ffmpeg.exe");
                    if (File.Exists(exe)) return exe;
                }
                catch (ArgumentException) { /* bad PATH entry */ }
            }
            return null;
        }

        /// <summary>Starts ffmpeg and waits for its first progress line; sets <see cref="StartUtc"/>.</summary>
        public void Start()
        {
            if (string.IsNullOrEmpty(_ffmpeg) || !File.Exists(_ffmpeg)) throw new RefusedException("ffmpeg was not found (use --ffmpeg <path>).");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_outPath)));
            _ffLog = new StreamWriter(_logPath, false, new System.Text.UTF8Encoding(false)) { AutoFlush = true };

            // -t caps the output (review I1): if the driver is ended hard (console closed, Task Manager, a harness timeout) and
            // can never send q, ffmpeg still stops by itself and finalizes the file instead of capturing the desktop for ever.
            string Args(string output) => string.Format(CultureInfo.InvariantCulture,
                "-hide_banner -y -f gdigrab -framerate 30 -offset_x {0} -offset_y {1} -video_size {2}x{3} -draw_mouse 1 -i desktop " +
                "-c:v libx264 -preset ultrafast -crf 12 -pix_fmt yuv444p -an -t {4} \"{5}\"",
                _area.X, _area.Y, _area.Width, _area.Height, MaxCaptureSeconds, output);
            string args = Args(_outPath);
            var psi = new ProcessStartInfo(_ffmpeg, args)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            _log.Info("recorder: starting ffmpeg (" + _area.Width + "x" + _area.Height + " at " + _area.X + "," + _area.Y + ", capped at " + MaxCaptureSeconds +
                      " s) -> " + Path.GetFileName(_outPath));
            _log.Info("recorder: ffmpeg " + Args(Path.GetFileName(_outPath)));
            _proc = Process.Start(psi);
            if (_proc == null) throw new DriverFailure("ffmpeg did not start.");
            _proc.OutputDataReceived += (s, e) => { };
            _proc.ErrorDataReceived += OnStderr;
            _proc.BeginOutputReadLine();
            _proc.BeginErrorReadLine();

            if (!_gotTime.WaitOne(TimeSpan.FromSeconds(_pacing.RecorderStartSeconds)))
            {
                SafeStop();
                throw new DriverFailure("ffmpeg produced no progress report within " + _pacing.RecorderStartSeconds + " s (see " + Path.GetFileName(_logPath) + ").");
            }
            _log.Info("recorder: capturing; recording start " + _startUtc.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " UTC");
        }

        private void OnStderr(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            lock (_gate)
            {
                try { if (_ffLog != null) _ffLog.WriteLine(e.Data); } catch (ObjectDisposedException) { }
            }
            if (_gotTime.WaitOne(0)) return;
            Match st = InputStart.Match(e.Data);
            if (st.Success)
            {
                double epoch = double.Parse(st.Groups[1].Value, CultureInfo.InvariantCulture);
                DateTime captured = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch);
                if (Math.Abs((captured - DateTime.UtcNow).TotalSeconds) < 30) _captureStartUtc = captured;
                return;
            }
            // ffmpeg writes progress with carriage returns; a line may hold several reports. Use the first.
            Match m = ProgressTime.Match(e.Data);
            if (!m.Success) return;
            double reported = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600.0 +
                              int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60.0 +
                              double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            DateTime fromProgress = DateTime.UtcNow.AddSeconds(-reported); // brief: now minus the reported time (late by the encoder lag)
            _startUtc = _captureStartUtc ?? fromProgress;
            _log.Info("recorder: start reference " + (_captureStartUtc.HasValue ? "from the capture clock" : "from the first progress report") +
                      "; the first progress report would have given " + fromProgress.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " UTC (" +
                      (fromProgress - _startUtc).TotalSeconds.ToString("+0.00;-0.00", CultureInfo.InvariantCulture) + " s)");
            _gotTime.Set();
        }

        /// <summary>Stops ffmpeg by writing "q" to its stdin and waits for it to finish writing the file. Safe to call twice.</summary>
        public void Stop()
        {
            lock (_gate)
            {
                if (_stopped) return;
                _stopped = true;
            }
            SafeStop();
        }

        private void SafeStop()
        {
            if (_proc == null) return;
            try
            {
                if (_proc.HasExited)
                {
                    _log.Warn("recorder: ffmpeg had already stopped by itself (exit code " + _proc.ExitCode + "): the capture reached its " +
                              MaxCaptureSeconds + " s cap or failed (see " + Path.GetFileName(_logPath) + ").");
                }
                else
                {
                    _log.Info("recorder: stopping ffmpeg (q)");
                    _proc.StandardInput.WriteLine("q");
                    _proc.StandardInput.Flush();
                    _proc.StandardInput.Close();
                    // Never kill ffmpeg: that would leave a truncated file. A long wait is acceptable for the final mux.
                    if (!_proc.WaitForExit((int)(_pacing.RecorderStopSeconds * 1000)))
                    {
                        string msg = "recorder: ffmpeg (pid " + _proc.Id + ") did not exit within " + _pacing.RecorderStopSeconds +
                                     " s after q; it is left running and stops by itself at the " + MaxCaptureSeconds + " s cap.";
                        _log.Error(msg);
                        Console.Error.WriteLine("*** " + msg + " ***");
                    }
                    else
                        _log.Info("recorder: ffmpeg exited with code " + _proc.ExitCode);
                }
            }
            catch (Exception ex)
            {
                _log.Error("recorder: stop failed: " + ex.Message);
            }
            finally
            {
                lock (_gate)
                {
                    try { if (_ffLog != null) { _ffLog.Dispose(); _ffLog = null; } } catch (Exception) { }
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
