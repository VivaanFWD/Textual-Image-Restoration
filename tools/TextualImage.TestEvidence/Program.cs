using TextualImage.TestEvidence;

if (args.Length == 0 ||
    (!string.Equals(args[0], "ingest", StringComparison.OrdinalIgnoreCase) &&
     !string.Equals(args[0], "backup", StringComparison.OrdinalIgnoreCase)))
{
    Console.Error.WriteLine("Usage: TextualImage.TestEvidence ingest --trx <path> --ledger <path> --manifest <path> --cases <path> --environment <path> --artifact-root <path>");
    Console.Error.WriteLine("   or: TextualImage.TestEvidence backup --ledger <path> --destination <path>");
    return 2;
}

var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (var index = 1; index < args.Length; index += 2)
{
    if (index + 1 >= args.Length || !args[index].StartsWith("--", StringComparison.Ordinal))
    {
        Console.Error.WriteLine($"Invalid option near argument: {args[index]}");
        return 2;
    }

    options[args[index]] = args[index + 1];
}

string Required(string name)
{
    if (!options.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value))
    {
        throw new ArgumentException($"Missing required option {name}.");
    }

    return value;
}

try
{
    if (string.Equals(args[0], "backup", StringComparison.OrdinalIgnoreCase))
    {
        var backup = TestEvidenceLedgerBackup.CreateBackup(Required("--ledger"), Required("--destination"));
        Console.WriteLine(
            $"Created verified test evidence backup with schema {backup.SchemaVersion}, " +
            $"{backup.RunCount} run(s), and {backup.ResultCount} result(s).");
        return 0;
    }

    var summary = TestEvidenceImporter.Import(
        Required("--trx"),
        Required("--ledger"),
        Required("--manifest"),
        Required("--cases"),
        options.TryGetValue("--environment", out var environmentPath) ? environmentPath : string.Empty,
        Required("--artifact-root"));

    Console.WriteLine(
        $"Stored {summary.ResultsStored} test result(s) in run {summary.RunId} with status {summary.RunStatus}; " +
        $"{summary.UnmappedResults} result(s) lacked registry metadata.");
    return summary.RunStatus == "passed" ? 0 : 1;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Test evidence ingestion failed: {exception.Message}");
    return 1;
}
