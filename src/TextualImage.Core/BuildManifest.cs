using System.Text.Json;
using System.Text.Json.Serialization;

namespace TextualImage.Core;

public sealed record BuildManifest(
    [property: JsonPropertyName("application_version")] string ApplicationVersion,
    [property: JsonPropertyName("build_id")] string BuildId,
    [property: JsonPropertyName("source_revision")] string SourceRevision,
    [property: JsonPropertyName("source_tree_hash")] string SourceTreeHash,
    [property: JsonPropertyName("build_timestamp_utc")] DateTimeOffset BuildTimestampUtc,
    [property: JsonPropertyName("api_protocol_version")] string ApiProtocolVersion,
    [property: JsonPropertyName("database_schema_version")] string DatabaseSchemaVersion,
    [property: JsonPropertyName("document_set_revision")] string DocumentSetRevision,
    [property: JsonPropertyName("dependency_lock_hash")] string DependencyLockHash)
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = false
    };

    public static BuildManifest Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }

    public static BuildManifest Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        var manifest = JsonSerializer.Deserialize<BuildManifest>(json, SerializerOptions)
            ?? throw new InvalidDataException("The version manifest is empty.");
        manifest.Validate();
        return manifest;
    }

    private void Validate()
    {
        Require(ApplicationVersion, "application_version");
        Require(BuildId, "build_id");
        Require(SourceRevision, "source_revision");
        Require(SourceTreeHash, "source_tree_hash");
        Require(ApiProtocolVersion, "api_protocol_version");
        Require(DatabaseSchemaVersion, "database_schema_version");
        Require(DocumentSetRevision, "document_set_revision");
        Require(DependencyLockHash, "dependency_lock_hash");

        if (BuildTimestampUtc == default)
        {
            throw new InvalidDataException("The version manifest is missing build_timestamp_utc.");
        }
    }

    private static void Require(string value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException($"The version manifest is missing {fieldName}.");
        }
    }
}
