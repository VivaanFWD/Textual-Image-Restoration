using Microsoft.Data.Sqlite;

namespace TextualImage.TestEvidence;

public sealed record TestEvidenceBackupSummary(int SchemaVersion, int RunCount, int ResultCount);

public static class TestEvidenceLedgerBackup
{
    public static TestEvidenceBackupSummary CreateBackup(string ledgerPath, string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ledgerPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var sourcePath = Path.GetFullPath(ledgerPath);
        var backupPath = Path.GetFullPath(destinationPath);
        if (string.Equals(sourcePath, backupPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The backup destination must differ from the source ledger.", nameof(destinationPath));
        }

        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("The test evidence ledger does not exist.", sourcePath);
        }

        if (File.Exists(backupPath))
        {
            throw new IOException("The backup destination already exists; choose a new path to preserve prior backups.");
        }

        var destinationDirectory = Path.GetDirectoryName(backupPath);
        if (!string.IsNullOrWhiteSpace(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        using var source = OpenConnection(sourcePath, SqliteOpenMode.ReadOnly);
        using var destination = OpenConnection(backupPath, SqliteOpenMode.ReadWriteCreate);
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);

        var sourceSummary = ReadSummary(source);
        var backupSummary = ReadSummary(destination);
        if (backupSummary != sourceSummary)
        {
            throw new InvalidDataException("The test evidence backup did not preserve the source schema and row counts.");
        }

        return backupSummary;
    }

    private static SqliteConnection OpenConnection(string path, SqliteOpenMode mode)
    {
        return new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false
        }.ToString());
    }

    private static TestEvidenceBackupSummary ReadSummary(SqliteConnection connection)
    {
        using (var integrityCommand = connection.CreateCommand())
        {
            integrityCommand.CommandText = "PRAGMA integrity_check;";
            var result = integrityCommand.ExecuteScalar() as string;
            if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The test evidence database failed its integrity check.");
            }
        }

        return new TestEvidenceBackupSummary(
            ReadInt(connection, "SELECT MAX(schema_version) FROM ledger_schema;"),
            ReadInt(connection, "SELECT COUNT(*) FROM test_runs;"),
            ReadInt(connection, "SELECT COUNT(*) FROM test_results;"));
    }

    private static int ReadInt(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
