using Microsoft.Data.Sqlite;
using TextualImage.TestEvidence;

namespace TextualImage.Tests;

public sealed class TestEvidenceImporterTests
{
    [Fact]
    public void Import_PersistsOutcomesAndAppendsReruns()
    {
        var root = Path.Combine(Path.GetTempPath(), "textual-image-ledger-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var manifestPath = Path.Combine(root, "version-manifest.json");
            var casesPath = Path.Combine(root, "test-cases.json");
            var environmentPath = Path.Combine(root, "environment.json");
            var trxPath = Path.Combine(root, "test-results.trx");
            var ledgerPath = Path.Combine(root, "evidence.sqlite");
            var testId = "TextualImage.Tests.TestEvidenceImporterTests.Import_PersistsOutcomesAndAppendsReruns";

            File.WriteAllText(manifestPath, """
                {
                  "application_version": "0.1.0",
                  "build_id": "test-build",
                  "source_revision": "uncommitted",
                  "source_tree_hash": "sha256:test-source",
                  "build_timestamp_utc": "2026-12-29T00:00:00+00:00",
                  "api_protocol_version": "1.0",
                  "database_schema_version": "0",
                  "document_set_revision": "2.1",
                  "dependency_lock_hash": "sha256:test-dependencies"
                }
                """);
            File.WriteAllText(casesPath, $$"""
                {
                  "suite_name": "TextualImage.Tests",
                  "suite_version": "0.1.0",
                  "cases": [
                    {
                      "test_id": "{{testId}}",
                      "test_case_version": "1.0",
                      "requirement_ids": ["FR-11"],
                      "expected_summary": "Persist results and append reruns."
                    },
                    {
                      "test_id": "TextualImage.Tests.NotExecutedFixture",
                      "test_case_version": "1.0",
                      "requirement_ids": ["FR-11"],
                      "expected_summary": "Record tests absent from the TRX as not_run."
                    }
                  ]
                }
                """);
            File.WriteAllText(environmentPath, """
                {
                  "os_description": "test",
                  "processor_count": 4
                }
                """);
            File.WriteAllText(trxPath, $$"""
                <TestRun id="external-run">
                  <Times creation="2026-12-29T00:00:00Z" finish="2026-12-29T00:00:01Z" />
                  <Results>
                    <UnitTestResult testName="{{testId}}" outcome="Passed" duration="00:00:00.010" startTime="2026-12-29T00:00:00Z" endTime="2026-12-29T00:00:00.010Z" />
                    <UnitTestResult testName="Unregistered.Test.Case" outcome="Failed" duration="00:00:00.020" />
                  </Results>
                </TestRun>
                """);

            var firstRun = TestEvidenceImporter.Import(
                trxPath, ledgerPath, manifestPath, casesPath, environmentPath, root);
            var secondRun = TestEvidenceImporter.Import(
                trxPath, ledgerPath, manifestPath, casesPath, environmentPath, root);

            Assert.Equal("errored", firstRun.RunStatus);
            Assert.Equal(1, firstRun.UnmappedResults);
            Assert.Equal(3, firstRun.ResultsStored);
            Assert.NotEqual(firstRun.RunId, secondRun.RunId);

            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = ledgerPath,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString()))
            {
                connection.Open();

                using (var countCommand = connection.CreateCommand())
                {
                    countCommand.CommandText = "SELECT COUNT(*) FROM test_results;";
                    Assert.Equal(6L, (long)(countCommand.ExecuteScalar() ?? 0L));
                }

                using (var outcomesCommand = connection.CreateCommand())
                {
                    outcomesCommand.CommandText = "SELECT outcome FROM test_results WHERE run_id = $run_id ORDER BY outcome;";
                    outcomesCommand.Parameters.AddWithValue("$run_id", firstRun.RunId);
                    using var reader = outcomesCommand.ExecuteReader();
                    var outcomes = new List<string>();
                    while (reader.Read())
                    {
                        outcomes.Add(reader.GetString(0));
                    }

                    Assert.Equal(new[] { "failed", "not_run", "passed" }, outcomes);
                }

                using (var versionCommand = connection.CreateCommand())
                {
                    versionCommand.CommandText = "SELECT MAX(schema_version) FROM ledger_schema;";
                    Assert.Equal(2L, (long)(versionCommand.ExecuteScalar() ?? 0L));
                }

                using (var completedAtCommand = connection.CreateCommand())
                {
                    completedAtCommand.CommandText = "SELECT completed_at_utc FROM test_results WHERE run_id = $run_id AND test_id = $test_id;";
                    completedAtCommand.Parameters.AddWithValue("$run_id", firstRun.RunId);
                    completedAtCommand.Parameters.AddWithValue("$test_id", testId);
                    var completedAt = DateTimeOffset.Parse(Assert.IsType<string>(completedAtCommand.ExecuteScalar()));
                    Assert.Equal(
                        new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero).AddMilliseconds(10),
                        completedAt);
                }

                using var updateCommand = connection.CreateCommand();
                updateCommand.CommandText = "UPDATE test_results SET outcome = 'passed';";
                var exception = Assert.Throws<SqliteException>(() => updateCommand.ExecuteNonQuery());
                Assert.Contains("append-only", exception.Message, StringComparison.OrdinalIgnoreCase);
            }

            var backupPath = Path.Combine(root, "evidence-backup.sqlite");
            var backupSummary = TestEvidenceLedgerBackup.CreateBackup(ledgerPath, backupPath);
            Assert.Equal(new TestEvidenceBackupSummary(2, 2, 6), backupSummary);
            Assert.Throws<IOException>(() => TestEvidenceLedgerBackup.CreateBackup(ledgerPath, backupPath));

            using (var backupConnection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString()))
            {
                backupConnection.Open();
                using var backupUpdateCommand = backupConnection.CreateCommand();
                backupUpdateCommand.CommandText = "UPDATE test_results SET outcome = 'passed';";
                var backupException = Assert.Throws<SqliteException>(() => backupUpdateCommand.ExecuteNonQuery());
                Assert.Contains("append-only", backupException.Message, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
