using System;
using System.IO;

namespace DemoDriver
{
    internal enum RunMode
    {
        Seed,
        Record,
        All,
        GuardTest, // diagnostic: proves the abort guard fires (moves only the cursor, no clicks, no app)
        Dump, // diagnostic: launch, dump the UI Automation tree of the main window, close the app we started
        RecorderTest, // diagnostic: capture the stage for a few seconds with ffmpeg and stop it with q
        SelfTest, // diagnostic: the hiring-video data checks (parser, fill ...); no app, no stage, no recorder, no input
    }

    /// <summary>Command line of the driver.</summary>
    internal sealed class Options
    {
        public string ExePath;
        public string DataDir;
        public string StoryboardPath;
        public string OutDir;
        public RunMode Mode = RunMode.Seed;
        public bool DryRun;
        public bool NoVoice;
        public string Voice;
        public int? Rate;
        public string RecordPath;
        public string FfmpegPath;
        public string TestRealDb; // --test-realdb <scratch file>: guard self-test mode only
        public bool PlayAudio;    // --play-audio: narration also goes to the speakers (off: the video mixes the WAVs afterwards)
        public bool KeepData;     // --keep-data: record mode only, do not re-create the demo data folder (development)
        public int StartScene = 1; // --start-scene N: record mode, skip scenes before N (needs --keep-data when N > 1)
        public int StopAfter = 10; // --stop-after N: record mode, exit the app cleanly after scene N (development)
        public bool DumpUi;       // --dump-ui: write a UIA dump of every window the recorded pass opens (development)
        public int TestExitAfter;     // --test-exit-after <s>: --mode recorder or record; ends the process abruptly (Environment.Exit) to prove the recorder is stopped with q

        public const string Usage =
            "DemoDriver --exe <app.exe> [--data <dir>] [--storyboard <file>] [--out <dir>]\r\n" +
            "           [--mode seed|record|all|selftest] [--dry-run] [--no-voice] [--voice <name>] [--rate <n>]\r\n" +
            "           [--record <rawVideoPath>] [--ffmpeg <ffmpeg.exe>]\r\n" +
            "  --mode selftest  data checks of the hiring-video code only (no app, stage, recorder or input; --out is optional)\r\n" +
            "  --dry-run   fast pacing and no voice (still moves the real mouse and types)\r\n" +
            "  --test-realdb <file>  guard self-test only (--mode guardtest): watch a scratch file and modify it, expect exit 9\r\n" +
            "  --record <raw.mkv>  capture the screen with ffmpeg during the recorded pass; --ffmpeg <ffmpeg.exe> overrides the search\r\n" +
            "  --play-audio  narration also plays through the speakers (default off; the video mixes the WAV files afterwards)\r\n" +
            "  --keep-data --start-scene <n> --stop-after <n> --dump-ui  development aids for the recorded pass";

        public static Options Parse(string[] args)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                switch (a)
                {
                    case "--exe": o.ExePath = Next(args, ref i, a); break;
                    case "--data": o.DataDir = Next(args, ref i, a); break;
                    case "--storyboard": o.StoryboardPath = Next(args, ref i, a); break;
                    case "--out": o.OutDir = Next(args, ref i, a); break;
                    case "--voice": o.Voice = Next(args, ref i, a); break;
                    case "--record": o.RecordPath = Next(args, ref i, a); break;
                    case "--test-realdb": o.TestRealDb = Next(args, ref i, a); break;
                    case "--ffmpeg": o.FfmpegPath = Next(args, ref i, a); break;
                    case "--rate":
                        int rate;
                        if (!int.TryParse(Next(args, ref i, a), out rate) || rate < -10 || rate > 10)
                            throw new UsageException("--rate must be an integer from -10 to 10");
                        o.Rate = rate;
                        break;
                    case "--mode":
                        string m = Next(args, ref i, a).ToLowerInvariant();
                        if (m == "seed") o.Mode = RunMode.Seed;
                        else if (m == "record") o.Mode = RunMode.Record;
                        else if (m == "all") o.Mode = RunMode.All;
                        else if (m == "dump") o.Mode = RunMode.Dump;
                        else if (m == "guardtest") o.Mode = RunMode.GuardTest;
                        else if (m == "recorder") o.Mode = RunMode.RecorderTest;
                        else if (m == "selftest") o.Mode = RunMode.SelfTest;
                        else throw new UsageException("--mode must be seed, record, all or selftest (got '" + m + "')");
                        break;
                    case "--dry-run": o.DryRun = true; break;
                    case "--play-audio": o.PlayAudio = true; break;
                    case "--test-exit-after":
                        int te;
                        if (!int.TryParse(Next(args, ref i, a), out te) || te < 1) throw new UsageException("--test-exit-after must be a number of seconds");
                        o.TestExitAfter = te;
                        break;
                    case "--keep-data": o.KeepData = true; break;
                    case "--dump-ui": o.DumpUi = true; break;
                    case "--start-scene":
                        int sc;
                        if (!int.TryParse(Next(args, ref i, a), out sc) || sc < 1 || sc > 8) throw new UsageException("--start-scene must be 1-8");
                        o.StartScene = sc;
                        break;
                    case "--stop-after":
                        int sa;
                        if (!int.TryParse(Next(args, ref i, a), out sa) || sa < 1 || sa > 10) throw new UsageException("--stop-after must be 1-10");
                        o.StopAfter = sa;
                        break;
                    case "--no-voice": o.NoVoice = true; break;
                    case "--help":
                    case "-h":
                    case "/?":
                        throw new UsageException("Usage:\r\n" + Usage);
                    default:
                        throw new UsageException("Unknown argument '" + a + "'.\r\n" + Usage);
                }
            }

            if (o.TestExitAfter > 0 && o.Mode != RunMode.RecorderTest && o.Mode != RunMode.Record)
                throw new UsageException("--test-exit-after is only allowed with --mode recorder or --mode record.");
            if (o.Mode == RunMode.Record && !o.KeepData)
                throw new UsageException("--mode record plays on an already seeded demo folder: add --keep-data, or use --mode all (seed pass first).");
            if ((o.KeepData || o.StartScene != 1 || o.StopAfter != 10) && o.Mode != RunMode.Record)
                throw new UsageException("--keep-data, --start-scene and --stop-after are only allowed with --mode record.");
            if (o.StartScene > 1 && !o.KeepData)
                throw new UsageException("--start-scene > 1 needs --keep-data (the data folder must hold the earlier scenes' orders).");
            string repo = FindRepoRoot();
            if (o.TestRealDb != null && o.Mode != RunMode.GuardTest)
                throw new UsageException("--test-realdb is only allowed with --mode guardtest.");
            if (o.TestRealDb != null) o.TestRealDb = Path.GetFullPath(o.TestRealDb);

            if (string.IsNullOrEmpty(o.ExePath) && repo != null)
                o.ExePath = Path.Combine(repo, "WindowsFormsApplication3", "bin", "Release", "net48", "WindowsFormsApplication3.exe");
            if (string.IsNullOrEmpty(o.StoryboardPath) && repo != null)
                o.StoryboardPath = Path.Combine(repo, "docs", "demo", "storyboard.md");
            if (string.IsNullOrEmpty(o.OutDir) && repo != null && o.Mode == RunMode.SelfTest)
                o.OutDir = Path.Combine(repo, "artifacts", "demo", "selftest");
            else if (string.IsNullOrEmpty(o.OutDir) && repo != null)
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
                o.OutDir = Path.Combine(repo, "artifacts", "demo", (o.DryRun ? "dryrun-" : string.Empty) + stamp);
            }

            if (string.IsNullOrEmpty(o.OutDir)) throw new UsageException("--out is required (repo root not found).");
            if (o.Mode != RunMode.SelfTest)
            {
                if (string.IsNullOrEmpty(o.ExePath)) throw new UsageException("--exe is required (repo root not found).");
                if (string.IsNullOrEmpty(o.StoryboardPath)) throw new UsageException("--storyboard is required (repo root not found).");
                o.ExePath = Path.GetFullPath(o.ExePath);
                o.StoryboardPath = Path.GetFullPath(o.StoryboardPath);
            }

            o.OutDir = Path.GetFullPath(o.OutDir);
            if (!string.IsNullOrEmpty(o.DataDir)) o.DataDir = Path.GetFullPath(o.DataDir);
            return o;
        }

        private static string Next(string[] args, ref int i, string name)
        {
            if (i + 1 >= args.Length) throw new UsageException(name + " needs a value.");
            i++;
            return args[i];
        }

        /// <summary>Walks up from the current directory and the exe directory looking for the solution file.</summary>
        internal static string FindRepoRoot()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppDomain.CurrentDomain.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "WindowsFormsApplication3.sln")))
                        return dir.FullName;
                    dir = dir.Parent;
                }
            }
            return null;
        }
    }
}
