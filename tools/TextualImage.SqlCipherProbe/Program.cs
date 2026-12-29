using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using SQLitePCL;

if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
{
    Console.Error.WriteLine("Usage: TextualImage.SqlCipherProbe <database-path>");
    return 2;
}

var databasePath = Path.GetFullPath(args[0]);
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
var key = RandomNumberGenerator.GetBytes(32);
raw.SetProvider(new SQLite3Provider_sqlcipher());

string cipherVersion;
using (var connection = OpenEncryptedDatabase(databasePath, key))
{
    using var versionCommand = connection.CreateCommand();
    versionCommand.CommandText = "PRAGMA cipher_version;";
    cipherVersion = versionCommand.ExecuteScalar() as string
        ?? throw new InvalidOperationException("The SQLCipher native library did not report its cipher version.");

    using var createCommand = connection.CreateCommand();
    createCommand.CommandText = "CREATE TABLE encryption_probe (value TEXT NOT NULL); INSERT INTO encryption_probe (value) VALUES ('encrypted-marker');";
    createCommand.ExecuteNonQuery();
}

var fileHeader = new byte[16];
using (var database = File.OpenRead(databasePath))
{
    database.ReadExactly(fileHeader);
}

if (fileHeader.AsSpan().SequenceEqual("SQLite format 3\0"u8))
{
    throw new InvalidDataException("The SQLCipher database retained the plaintext SQLite file header.");
}

var wrongKey = key.ToArray();
wrongKey[0] ^= 0xff;
try
{
    using var wrongKeyConnection = OpenEncryptedDatabase(databasePath, wrongKey);
    using var wrongKeyCommand = wrongKeyConnection.CreateCommand();
    wrongKeyCommand.CommandText = "SELECT value FROM encryption_probe;";
    _ = wrongKeyCommand.ExecuteScalar();
    throw new InvalidDataException("SQLCipher accepted an incorrect database key.");
}
catch (SqliteException)
{
}

using (var reopenedConnection = OpenEncryptedDatabase(databasePath, key))
{
    using var readCommand = reopenedConnection.CreateCommand();
    readCommand.CommandText = "SELECT value FROM encryption_probe;";
    var value = readCommand.ExecuteScalar() as string;
    if (value != "encrypted-marker")
    {
        throw new InvalidDataException("The encrypted database contents could not be read with the original key.");
    }
}

Console.WriteLine($"SQLCipher {cipherVersion}; encrypted header verified; correct-key read verified; wrong-key read rejected.");
return 0;

static SqliteConnection OpenEncryptedDatabase(string path, byte[] key)
{
    var connection = new SqliteConnection(new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Pooling = false
    }.ToString());
    connection.Open();

    using var keyCommand = connection.CreateCommand();
    keyCommand.CommandText = $"PRAGMA key = \"x'{Convert.ToHexString(key)}'\";";
    keyCommand.ExecuteNonQuery();
    return connection;
}
