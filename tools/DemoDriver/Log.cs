using System;
using System.Diagnostics;
using System.IO;

namespace DemoDriver
{
    /// <summary>Exit codes of the driver. REAL DB CHANGED is deliberately distinct.</summary>
    internal static class ExitCodes
    {
        public const int Ok = 0;
        public const int Failure = 1;         // timeout, assertion, unexpected dialog
        public const int BadArguments = 2;    // command line or storyboard problem
        public const int InputGuardAbort = 3; // someone touched the mouse / the app lost the foreground
        public const int Refused = 4;         // unsafe data folder, wrong currency symbol, missing exe
        public const int RealDbChanged = 9;   // the real shop database changed during the run
    }

    /// <summary>The driver stopped because the input guard fired (cursor moved or foreground lost).</summary>
    internal sealed class GuardAbortException : Exception
    {
        public GuardAbortException(string message) : base(message) { }
    }

    /// <summary>A step failed (timeout, wrong value, unexpected dialog).</summary>
    internal sealed class DriverFailure : Exception
    {
        public DriverFailure(string message) : base(message) { }
    }

    /// <summary>A precondition makes the run unsafe or impossible; nothing was touched.</summary>
    internal sealed class RefusedException : Exception
    {
        public RefusedException(string message) : base(message) { }
    }

    /// <summary>Command line or storyboard problem.</summary>
    internal sealed class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }

    /// <summary>driver.log: every action and every assertion, flushed per line.</summary>
    internal sealed class DriverLog : IDisposable
    {
        private readonly StreamWriter _writer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly object _gate = new object();

        public DriverLog(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            _writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
        }

        public double Elapsed
        {
            get { return _clock.Elapsed.TotalSeconds; }
        }

        public void Write(string kind, string message)
        {
            string line = string.Format("{0:HH:mm:ss.fff} +{1,7:F2}s {2,-7} {3}", DateTime.Now, _clock.Elapsed.TotalSeconds, kind, message);
            lock (_gate)
            {
                _writer.WriteLine(line);
                Console.WriteLine(line);
            }
        }

        public void Info(string message) { Write("INFO", message); }

        public void Action(string message) { Write("ACTION", message); }

        public void Warn(string message) { Write("WARN", message); }

        public void Error(string message) { Write("ERROR", message); }

        /// <summary>Records an assertion; throws <see cref="DriverFailure"/> when it does not hold.</summary>
        public void Assert(string key, string expected, string actual)
        {
            if (string.Equals(expected, actual, StringComparison.Ordinal))
            {
                Write("PASS", key + " | " + expected + " | " + actual);
                return;
            }

            Write("FAIL", key + " | expected: " + expected + " | actual: " + actual);
            throw new DriverFailure("Assertion failed: " + key + " expected '" + expected + "' but was '" + actual + "'");
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _writer.Dispose();
            }
        }
    }
}
