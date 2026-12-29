using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using TextualImage.Core;

namespace TextualImage.TestEvidence;

public sealed record TestCaseDefinition(
    [property: JsonPropertyName("test_id")] string TestId,
    [property: JsonPropertyName("test_case_version")] string TestCaseVersion,
    [property: JsonPropertyName("requirement_ids")] IReadOnlyList<string> RequirementIds,
    [property: JsonPropertyName("expected_summary")] string ExpectedSummary);

public sealed record TestCaseRegistry(
    [property: JsonPropertyName("suite_name")] string SuiteName,
    [property: JsonPropertyName("suite_version")] string SuiteVersion,
    [property: JsonPropertyName("cases")] IReadOnlyList<TestCaseDefinition> Cases);

public sealed record TestEvidenceImportSummary(
    string RunId,
    string RunStatus,
    int ResultsStored,
    int UnmappedResults);

public static class TestEvidenceImporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false
    };

    public static TestEvidenceImportSummary Import(
        string trxPath,
        string ledgerPath,
        string manifestPath,
        string casesPath,
        string environmentPath,
        string artifactRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trxPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(ledgerPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(casesPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactRoot);

        var manifest = BuildManifest.Load(manifestPath);
        var registry = LoadRegistry(casesPath);
        var trxExists = File.Exists(trxPath);
        var trx = trxExists ? ReadTrx(trxPath) : TrxRun.Missing;
        var environmentJson = File.Exists(environmentPath)
            ? File.ReadAllText(environmentPath)
            : "{}";
        ValidateJsonObject(environmentJson, "environment");

        var artifactReference = trxExists ? MakeRelativePath(artifactRoot, trxPath) : null;
        var artifactReferencesJson = JsonSerializer.Serialize(
            artifactReference is null ? Array.Empty<string>() : new[] { artifactReference },
            JsonOptions);
        var actualResults = trx.Results.ToLookup(result => result.TestName, StringComparer.OrdinalIgnoreCase);
        var registeredIds = new HashSet<string>(registry.Cases.Select(testCase => testCase.TestId), StringComparer.OrdinalIgnoreCase);
        var pendingResults = new List<PendingResult>();
        var unmappedResults = 0;

        foreach (var testCase in registry.Cases)
        {
            var matches = actualResults[testCase.TestId].ToArray();
            if (matches.Length == 0)
            {
                pendingResults.Add(new PendingResult(
                    testCase,
                    "not_run",
                    "The registered test has no result in the TRX artifact.",
                    null,
                    null,
                    null,
                    "No outcome was present in the test artifact."));
                continue;
            }

            foreach (var result in matches)
            {
                pendingResults.Add(new PendingResult(
                    testCase,
                    result.Outcome,
                    $"TRX outcome: {result.RawOutcome}",
                    result.DurationMilliseconds,
                    result.StartedAtUtc,
                    result.CompletedAtUtc,
                    result.Outcome is "failed" or "errored"
                        ? "Failure details remain in the local TRX artifact."
                        : null));
            }
        }

        foreach (var result in trx.Results.Where(result => !registeredIds.Contains(result.TestName)))
        {
            unmappedResults++;
            pendingResults.Add(new PendingResult(
                new TestCaseDefinition(
                    $"unmapped:{result.TestName}",
                    "unmapped",
                    Array.Empty<string>(),
                    "A registered test case should have an explicit expected summary."),
                result.Outcome,
                $"TRX outcome: {result.RawOutcome}; test metadata mapping is missing.",
                result.DurationMilliseconds,
                result.StartedAtUtc,
                result.CompletedAtUtc,
                "Test registry mapping is missing; release evidence is incomplete."));
        }

        var outcomes = pendingResults.Select(result => result.Outcome).ToArray();
        var runStatus = !trxExists || unmappedResults > 0 || outcomes.Contains("errored", StringComparer.Ordinal)
            ? "errored"
            : outcomes.Contains("failed", StringComparer.Ordinal)
                ? "failed"
                : outcomes.Any(outcome => outcome is "skipped" or "blocked" or "not_run")
                    ? "partial"
                    : "passed";

        var ledgerDirectory = Path.GetDirectoryName(Path.GetFullPath(ledgerPath));
        if (!string.IsNullOrWhiteSpace(ledgerDirectory))
        {
            Directory.CreateDirectory(ledgerDirectory);
        }

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = ledgerPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString());
        connection.Open();
        InitializeLedger(connection);

        var runId = Guid.NewGuid().ToString("N");
        using var transaction = connection.BeginTransaction();
        InsertRun(
            connection,
            transaction,
            runId,
            trx.ExternalRunId,
            registry,
            manifest,
            environmentJson,
            trxExists ? HashFile(trxPath) : null,
            artifactReferencesJson,
            runStatus,
            trx.StartedAtUtc,
            trx.CompletedAtUtc);

        foreach (var result in pendingResults)
        {
            InsertResult(connection, transaction, runId, result, artifactReferencesJson, manifest);
        }

        transaction.Commit();
        return new TestEvidenceImportSummary(runId, runStatus, pendingResults.Count, unmappedResults);
    }

    private static TestCaseRegistry LoadRegistry(string path)
    {
        var registry = JsonSerializer.Deserialize<TestCaseRegistry>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidDataException("The test case registry is empty.");

        if (string.IsNullOrWhiteSpace(registry.SuiteName) ||
            string.IsNullOrWhiteSpace(registry.SuiteVersion) ||
            registry.Cases is null ||
            registry.Cases.Count == 0)
        {
            throw new InvalidDataException("The test case registry must include a suite name, version, and cases.");
        }

        foreach (var testCase in registry.Cases)
        {
            if (string.IsNullOrWhiteSpace(testCase.TestId) ||
                string.IsNullOrWhiteSpace(testCase.TestCaseVersion) ||
                string.IsNullOrWhiteSpace(testCase.ExpectedSummary) ||
                testCase.RequirementIds is null)
            {
                throw new InvalidDataException("Every test case must have an ID, case version, requirement IDs, and expected summary.");
            }
        }

        if (registry.Cases.Select(testCase => testCase.TestId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != registry.Cases.Count)
        {
            throw new InvalidDataException("Test IDs in the registry must be unique.");
        }

        return registry;
    }

    private static TrxRun ReadTrx(string path)
    {
        var document = XDocument.Load(path);
        var root = document.Root ?? throw new InvalidDataException("The TRX document has no root element.");
        var times = root.Descendants().FirstOrDefault(element => element.Name.LocalName == "Times");
        var results = root.Descendants()
            .Where(element => element.Name.LocalName == "UnitTestResult")
            .Select(ParseResult)
            .ToArray();

        return new TrxRun(
            (string?)root.Attribute("id"),
            ParseTimestamp((string?)times?.Attribute("creation")),
            ParseTimestamp((string?)times?.Attribute("finish")),
            results);
    }

    private static TrxResult ParseResult(XElement element)
    {
        var rawOutcome = (string?)element.Attribute("outcome") ?? "Unknown";
        var outcome = rawOutcome.ToLowerInvariant() switch
        {
            "passed" => "passed",
            "failed" => "failed",
            "notexecuted" or "not executed" or "skipped" => "skipped",
            "inconclusive" => "blocked",
            "timeout" or "aborted" or "error" => "errored",
            _ => "errored"
        };
        var duration = TimeSpan.TryParse(
            (string?)element.Attribute("duration"),
            CultureInfo.InvariantCulture,
            out var parsedDuration)
            ? (long?)parsedDuration.TotalMilliseconds
            : null;

        return new TrxResult(
            (string?)element.Attribute("testName") ?? "unnamed-test",
            rawOutcome,
            outcome,
            duration,
            ParseTimestamp((string?)element.Attribute("startTime")),
            ParseTimestamp((string?)element.Attribute("endTime")));
    }

    private static void InitializeLedger(SqliteConnection connection)
    {
        using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA synchronous = FULL;";
            pragma.ExecuteNonQuery();
        }

        using var transaction = connection.BeginTransaction();
        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS ledger_schema (
                schema_version INTEGER PRIMARY KEY,
                applied_at_utc TEXT NOT NULL,
                migration_checksum TEXT NOT NULL
            );
            """);

        var currentVersion = ReadCurrentSchemaVersion(connection, transaction);
        if (currentVersion is > 2)
        {
            throw new InvalidDataException($"Test evidence schema version {currentVersion} is newer than this tool supports.");
        }

        if (currentVersion is null)
        {
            ExecuteSchemaCommand(connection, transaction, """
                CREATE TABLE test_runs (
                run_id TEXT PRIMARY KEY,
                external_run_id TEXT,
                suite_name TEXT NOT NULL,
                suite_version TEXT NOT NULL,
                run_status TEXT NOT NULL,
                started_at_utc TEXT NOT NULL,
                completed_at_utc TEXT NOT NULL,
                application_version TEXT NOT NULL,
                build_id TEXT NOT NULL,
                source_revision TEXT NOT NULL,
                source_tree_hash TEXT NOT NULL,
                api_protocol_version TEXT NOT NULL,
                database_schema_version TEXT NOT NULL,
                document_set_revision TEXT NOT NULL,
                dependency_lock_hash TEXT NOT NULL,
                environment_json TEXT NOT NULL,
                trx_sha256 TEXT,
                artifact_references_json TEXT NOT NULL
            );
                CREATE TABLE test_results (
                result_id TEXT PRIMARY KEY,
                run_id TEXT NOT NULL REFERENCES test_runs(run_id),
                test_id TEXT NOT NULL,
                test_case_version TEXT NOT NULL,
                requirement_ids_json TEXT NOT NULL,
                outcome TEXT NOT NULL CHECK (outcome IN ('passed','failed','errored','skipped','blocked','not_run')),
                expected_summary TEXT NOT NULL,
                actual_summary TEXT NOT NULL,
                duration_ms INTEGER,
                started_at_utc TEXT,
                error_summary TEXT,
                artifact_references_json TEXT NOT NULL,
                application_version TEXT NOT NULL,
                build_id TEXT NOT NULL,
                source_revision TEXT NOT NULL,
                source_tree_hash TEXT NOT NULL,
                api_protocol_version TEXT NOT NULL,
                database_schema_version TEXT NOT NULL,
                document_set_revision TEXT NOT NULL,
                dependency_lock_hash TEXT NOT NULL
            );
                CREATE INDEX ix_test_results_test_id ON test_results(test_id);
                CREATE INDEX ix_test_results_run_id ON test_results(run_id);
                CREATE TRIGGER immutable_test_runs_update
            BEFORE UPDATE ON test_runs BEGIN SELECT RAISE(ABORT, 'test_runs are append-only'); END;
                CREATE TRIGGER immutable_test_runs_delete
            BEFORE DELETE ON test_runs BEGIN SELECT RAISE(ABORT, 'test_runs are append-only'); END;
                CREATE TRIGGER immutable_test_results_update
            BEFORE UPDATE ON test_results BEGIN SELECT RAISE(ABORT, 'test_results are append-only'); END;
                CREATE TRIGGER immutable_test_results_delete
            BEFORE DELETE ON test_results BEGIN SELECT RAISE(ABORT, 'test_results are append-only'); END;
            """);
            InsertSchemaVersion(connection, transaction, 1, "sha256:phase02-ledger-schema-v1");
            currentVersion = 1;
        }

        if (currentVersion == 1)
        {
            ExecuteSchemaCommand(connection, transaction, "ALTER TABLE test_results ADD COLUMN completed_at_utc TEXT;");
            InsertSchemaVersion(connection, transaction, 2, "sha256:phase02-ledger-schema-v2");
            currentVersion = 2;
        }

        if (currentVersion != 2)
        {
            throw new InvalidDataException($"Test evidence schema version {currentVersion} is not supported.");
        }

        transaction.Commit();
    }

    private static void InsertRun(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string runId,
        string? externalRunId,
        TestCaseRegistry registry,
        BuildManifest manifest,
        string environmentJson,
        string? trxHash,
        string artifactReferencesJson,
        string runStatus,
        DateTimeOffset? startedAtUtc,
        DateTimeOffset? completedAtUtc)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO test_runs (
                run_id, external_run_id, suite_name, suite_version, run_status,
                started_at_utc, completed_at_utc, application_version, build_id,
                source_revision, source_tree_hash, api_protocol_version,
                database_schema_version, document_set_revision, dependency_lock_hash,
                environment_json, trx_sha256, artifact_references_json
            ) VALUES (
                $run_id, $external_run_id, $suite_name, $suite_version, $run_status,
                $started_at, $completed_at, $application_version, $build_id,
                $source_revision, $source_tree_hash, $api_protocol_version,
                $database_schema_version, $document_set_revision, $dependency_lock_hash,
                $environment_json, $trx_sha256, $artifact_refs
            );
            """;
        command.Parameters.AddWithValue("$run_id", runId);
        command.Parameters.AddWithValue("$external_run_id", (object?)externalRunId ?? DBNull.Value);
        command.Parameters.AddWithValue("$suite_name", registry.SuiteName);
        command.Parameters.AddWithValue("$suite_version", registry.SuiteVersion);
        command.Parameters.AddWithValue("$run_status", runStatus);
        command.Parameters.AddWithValue("$started_at", (startedAtUtc ?? DateTimeOffset.UtcNow).ToString("O"));
        command.Parameters.AddWithValue("$completed_at", (completedAtUtc ?? DateTimeOffset.UtcNow).ToString("O"));
        AddManifestParameters(command, manifest);
        command.Parameters.AddWithValue("$environment_json", environmentJson);
        command.Parameters.AddWithValue("$trx_sha256", (object?)trxHash ?? DBNull.Value);
        command.Parameters.AddWithValue("$artifact_refs", artifactReferencesJson);
        command.ExecuteNonQuery();
    }

    private static void InsertResult(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string runId,
        PendingResult result,
        string artifactReferencesJson,
        BuildManifest manifest)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO test_results (
                result_id, run_id, test_id, test_case_version, requirement_ids_json,
                outcome, expected_summary, actual_summary, duration_ms, started_at_utc,
                completed_at_utc, error_summary, artifact_references_json, application_version, build_id,
                source_revision, source_tree_hash, api_protocol_version,
                database_schema_version, document_set_revision, dependency_lock_hash
            ) VALUES (
                $result_id, $run_id, $test_id, $case_version, $requirement_ids_json,
                $outcome, $expected_summary, $actual_summary, $duration_ms, $started_at,
                $completed_at, $error_summary, $artifact_refs, $application_version, $build_id,
                $source_revision, $source_tree_hash, $api_protocol_version,
                $database_schema_version, $document_set_revision, $dependency_lock_hash
            );
            """;
        command.Parameters.AddWithValue("$result_id", Guid.NewGuid().ToString("N"));
        command.Parameters.AddWithValue("$run_id", runId);
        command.Parameters.AddWithValue("$test_id", result.TestCase.TestId);
        command.Parameters.AddWithValue("$case_version", result.TestCase.TestCaseVersion);
        command.Parameters.AddWithValue("$requirement_ids_json", JsonSerializer.Serialize(result.TestCase.RequirementIds, JsonOptions));
        command.Parameters.AddWithValue("$outcome", result.Outcome);
        command.Parameters.AddWithValue("$expected_summary", result.TestCase.ExpectedSummary);
        command.Parameters.AddWithValue("$actual_summary", result.ActualSummary);
        command.Parameters.AddWithValue("$duration_ms", (object?)result.DurationMilliseconds ?? DBNull.Value);
        command.Parameters.AddWithValue("$started_at", (object?)result.StartedAtUtc?.ToString("O") ?? DBNull.Value);
        command.Parameters.AddWithValue("$completed_at", (object?)result.CompletedAtUtc?.ToString("O") ?? DBNull.Value);
        command.Parameters.AddWithValue("$error_summary", (object?)result.ErrorSummary ?? DBNull.Value);
        command.Parameters.AddWithValue("$artifact_refs", artifactReferencesJson);
        AddManifestParameters(command, manifest);
        command.ExecuteNonQuery();
    }

    private static void AddManifestParameters(SqliteCommand command, BuildManifest manifest)
    {
        command.Parameters.AddWithValue("$application_version", manifest.ApplicationVersion);
        command.Parameters.AddWithValue("$build_id", manifest.BuildId);
        command.Parameters.AddWithValue("$source_revision", manifest.SourceRevision);
        command.Parameters.AddWithValue("$source_tree_hash", manifest.SourceTreeHash);
        command.Parameters.AddWithValue("$api_protocol_version", manifest.ApiProtocolVersion);
        command.Parameters.AddWithValue("$database_schema_version", manifest.DatabaseSchemaVersion);
        command.Parameters.AddWithValue("$document_set_revision", manifest.DocumentSetRevision);
        command.Parameters.AddWithValue("$dependency_lock_hash", manifest.DependencyLockHash);
    }

    private static int? ReadCurrentSchemaVersion(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT MAX(schema_version) FROM ledger_schema;";
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static void InsertSchemaVersion(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int version,
        string checksum)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO ledger_schema (schema_version, applied_at_utc, migration_checksum)
            VALUES ($version, $applied_at, $checksum);
            """;
        command.Parameters.AddWithValue("$version", version);
        command.Parameters.AddWithValue("$applied_at", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$checksum", checksum);
        command.ExecuteNonQuery();
    }

    private static void ExecuteSchemaCommand(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return "sha256:" + Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static void ValidateJsonObject(string json, string label)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"The {label} metadata must be a JSON object.");
        }
    }

    private static string MakeRelativePath(string root, string path)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        if (Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Test artifacts must be located under the artifact root.");
        }

        return relative.Replace('\\', '/');
    }

    private static DateTimeOffset? ParseTimestamp(string? value)
    {
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed.ToUniversalTime()
            : null;
    }

    private sealed record PendingResult(
        TestCaseDefinition TestCase,
        string Outcome,
        string ActualSummary,
        long? DurationMilliseconds,
        DateTimeOffset? StartedAtUtc,
        DateTimeOffset? CompletedAtUtc,
        string? ErrorSummary);

    private sealed record TrxRun(
        string? ExternalRunId,
        DateTimeOffset? StartedAtUtc,
        DateTimeOffset? CompletedAtUtc,
        IReadOnlyList<TrxResult> Results)
    {
        public static TrxRun Missing { get; } = new(null, null, null, Array.Empty<TrxResult>());
    }

    private sealed record TrxResult(
        string TestName,
        string RawOutcome,
        string Outcome,
        long? DurationMilliseconds,
        DateTimeOffset? StartedAtUtc,
        DateTimeOffset? CompletedAtUtc);
}
