using PizzaExpress.Cloud.Guard;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;
using PizzaExpress.Cloud.PeLab;
using Azure.ResourceManager;

// pe-lab: composition only. The commands are in LabCli (tested); what is built here is the real Azure wiring.
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

if (args.Length == 0 || args[0].ToLowerInvariant() is "help" or "--help" or "-h")
{
    // Help needs no settings and no sign-in.
    Console.Out.WriteLine(LabCli.UsageText);
    return args.Length == 0 ? 2 : 0;
}

try
{
    GuardStartup.VerifyTimeZone();

    static string? Setting(string name) => Environment.GetEnvironmentVariable(name);

    var subscription = GuardEnvironment.ReadSubscriptionId(Setting);
    var credential = AzureGuardFactory.DefaultCredential();
    var options = new AzureGuardOptions { SubscriptionId = subscription };
    using var http = new HttpClient();
    var log = new RedactingGuardLog(new ConsoleGuardLog(Console.Out));

    var groups = AzureGuardFactory.ResourceGroups(options, credential);

    // The guard's table holds the notes about labs started with --manual. Without its settings there is no note store (the ledger
    // line is still printed); `reap` needs the full settings and says so itself.
    ILabNotes? notes = null;
    try
    {
        notes = new LabNotes(AzureGuardFactory.StateTable(GuardEnvironment.Read(Setting), credential));
    }
    catch (ArgumentException)
    {
        // not configured for this command
    }

    var services = new LabServices
    {
        Notes = notes,
        Groups = groups,
        Costs = AzureGuardFactory.Costs(options, credential, groups),
        Prices = AzureGuardFactory.Prices(http),
        Clock = new ArmClock(http),
        Time = TimeProvider.System,
        Defender = AzureGuardFactory.Defender(options, credential),
        Probe = new ArmAccountProbe(new ArmClient(credential), subscription, credential, http),
        NewReaper = () =>
        {
            // GitHub mode: the alert goes to the email AND the run log line, and a raised alert makes the command exit non-zero.
            var full = GuardEnvironment.Read(Setting);
            var runtime = GuardRuntime.Create(full, credential, http, log, Console.Out.WriteLine, NotifyMode.GitHub);
            return runtime.NewReaper(GuardSettings.ReaperBName);
        },
        ReadFile = async path =>
        {
            if (new FileInfo(path).Length > 1_000_000)
            {
                throw new InvalidDataException("The file is larger than 1 MB.");
            }

            return await File.ReadAllTextAsync(path, cancel.Token);
        },
    };

    return await new LabCli(services, Console.Out, Console.Error).RunAsync(args, cancel.Token);
}
catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
{
    // A setting is missing or wrong, or the host cannot run (for example no time zone data): say which, never print a value.
    Console.Error.WriteLine("pe-lab cannot start: " + LogRedaction.Redact(ex.Message));
    return 2;
}
