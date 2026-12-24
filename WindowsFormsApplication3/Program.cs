using System;
using System.IO;
using System.Windows.Forms;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Services;

namespace WindowsFormsApplication3
{
    /// <summary>Application entry point and composition root.</summary>
    static class Program
    {
        [STAThread]
        static void Main()
        {
            // -- Global exception handlers --
            Application.ThreadException += OnUnhandledUiException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledDomainException;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // -- Composition root --
            // All services are wired here  -  Form1 receives them via constructor.
            // This is the only place in the codebase that calls 'new' on concrete
            // service implementations; everywhere else depends on interfaces.
            // The data folder is decided here, before anything can change the current directory.
            if (!TryGetStartupDataDirectory(out string dataDir, out string folderError))
            {
                MessageBox.Show(folderError, "Pizza Express - Cannot Open Database",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 1. Migrations (idempotent) + 2a. rolling daily auto-backup. An unreadable
            //    database ends here with recovery steps instead of an unhandled crash.
            string startupError = InitializeDataStore(dataDir);
            if (startupError != null)
            {
                MessageBox.Show(startupError, "Pizza Express - Cannot Open Database",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 2b. Wire services.
            IOrderRepository   repo     = new OrderRepository(dataDir);
            ISettingsRepository settings = new SettingsRepository(dataDir);
            ICartService        cart     = new CartService(settings);

            // 3. Staff PIN check (bypassed when no PIN is configured).
            if (PinLoginForm.PinRequired(settings))
            {
                using (var login = new PinLoginForm(settings))
                {
                    if (login.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                        return;   // user cancelled  -  exit cleanly
                }
            }

            // 4. The main window offers to resume an unfinished order once it is on screen.
            Application.Run(new Form1(repo, cart, settings, new DraftRepository(dataDir)));
        }

        /// <summary>
        /// The data folder for this run, or false with the message to show before closing. Never
        /// falls back to the real data folder when a training folder was asked for.
        /// </summary>
        internal static bool TryGetStartupDataDirectory(out string dataDir, out string error)
        {
            try
            {
                dataDir = DefaultDataDirectory();
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                dataDir = null;
                error = $"{DataDirectoryEnvVar} is not a usable folder path, so Pizza Express will close.\n\n" +
                        $"Problem: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Opens/migrates the database and takes the daily auto-backup. Returns null on
        /// success, or a recovery message (with the database and backup paths) when the
        /// database cannot be opened. A failed auto-backup is logged but never blocks startup.
        /// </summary>
        internal static string InitializeDataStore(string dataDir)
        {
            var logger = new FileLogger();
            try
            {
                DatabaseMigrator.Run(dataDir);
            }
            catch (Exception ex)
            {
                logger.Error("Database could not be opened at startup", ex);
                return "Pizza Express could not open its order database, so it will close to protect your data.\n\n" +
                       $"Problem: {ex.Message}\n\n" +
                       $"Database: {Path.Combine(dataDir, "orders.db")}\n" +
                       $"Daily backups: {Path.Combine(dataDir, "Backups")}\n\n" +
                       "To recover: rename orders.db, copy the newest orders_auto_*.db from the backups " +
                       "folder into the same place as orders.db, then start Pizza Express again.";
            }

            try
            {
                DatabaseBackupService.RunAutoBackup(dataDir);
            }
            catch (Exception ex)
            {
                logger.Error("Daily auto-backup failed", ex);
            }

            return null;
        }

        /// <summary>Environment variable that redirects all app data (database, backups, logs) to another folder.</summary>
        internal const string DataDirectoryEnvVar = "PIZZAEXPRESS_DATA_DIR";

        /// <summary>Test seam: forget the resolved data folder so the variable is read again.</summary>
        internal static void ResetDataDirectoryCache()
        {
            _dataDirectory = null;
        }

        private static string _dataDirectory;

        /// <summary>
        /// The single owner of the data-folder decision. Training/demo mode: when
        /// <see cref="DataDirectoryEnvVar"/> is set to a non-blank path it is used (trimmed, made
        /// absolute); otherwise <c>%APPDATA%\PizzaExpress</c>. Decided once, on first use at
        /// start-up, so a later current-directory change (file dialogs) cannot move the data.
        /// </summary>
        internal static string DefaultDataDirectory()
            => _dataDirectory ?? (_dataDirectory = ResolveDataDirectory());

        private static string ResolveDataDirectory()
        {
            string overrideDir = Environment.GetEnvironmentVariable(DataDirectoryEnvVar);
            if (!string.IsNullOrWhiteSpace(overrideDir))
                return Path.GetFullPath(overrideDir.Trim());

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "PizzaExpress");
        }

        private static void OnUnhandledUiException(object sender, System.Threading.ThreadExceptionEventArgs e)
        {
            WriteCrashLog(e.Exception);
            MessageBox.Show(
                $"An unexpected error occurred and has been logged.\n\n" +
                $"Error: {e.Exception.Message}\n\n" +
                $"Crash log saved to:\n{CrashLogPath()}",
                "Pizza Express - Unexpected Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private static void OnUnhandledDomainException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex)
                WriteCrashLog(ex);
        }

        private static void WriteCrashLog(Exception ex)
        {
            try
            {
                string logDir = CrashLogPath();
                Directory.CreateDirectory(logDir);

                string path = Path.Combine(logDir, $"crash_{DateTime.Now:yyyyMMdd_HHmmss}.log");
                File.WriteAllText(path,
                    $"Pizza Express Crash Log\n" +
                    $"========================\n" +
                    $"Date/Time : {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                    $"Version   : {Application.ProductVersion}\n\n" +
                    $"Exception : {ex.GetType().FullName}\n" +
                    $"Message   : {ex.Message}\n\n" +
                    $"Stack Trace:\n{ex.StackTrace}\n");
            }
            catch
            {
                // If we can't write a log, swallow silently  -  never throw inside an exception handler.
            }
        }

        /// <summary>Returns the crash log directory path for display in error messages.</summary>
        private static string CrashLogPath()
        {
            return Path.Combine(DefaultDataDirectory(), "Logs");
        }
    }
}
