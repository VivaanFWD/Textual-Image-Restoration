using TextualImage.Core;

namespace TextualImage.Tests;

public sealed class BuildManifestTests
{
    [Fact]
    public void Parse_RequiresVersionAndProvenanceFields()
    {
        var manifest = BuildManifest.Parse(ValidManifest);

        Assert.Equal("0.1.0", manifest.ApplicationVersion);
        Assert.Equal("build-123", manifest.BuildId);
        Assert.Equal("uncommitted", manifest.SourceRevision);
        Assert.Equal("sha256:source", manifest.SourceTreeHash);
        Assert.Equal("1.0", manifest.ApiProtocolVersion);
        Assert.Equal("0", manifest.DatabaseSchemaVersion);
        Assert.Equal("2.1", manifest.DocumentSetRevision);
        Assert.Equal("sha256:dependencies", manifest.DependencyLockHash);
    }

    [Fact]
    public void Parse_RejectsMissingRequiredVersionFields()
    {
        const string invalidManifest = """
            {
              "application_version": "0.1.0",
              "build_id": "build-123",
              "source_revision": "uncommitted",
              "source_tree_hash": "sha256:source",
              "build_timestamp_utc": "2026-12-29T00:00:00+00:00",
              "api_protocol_version": "1.0",
              "database_schema_version": "0",
              "document_set_revision": "2.1"
            }
            """;

        Assert.Throws<InvalidDataException>(() => BuildManifest.Parse(invalidManifest));
    }

    private const string ValidManifest = """
        {
          "application_version": "0.1.0",
          "build_id": "build-123",
          "source_revision": "uncommitted",
          "source_tree_hash": "sha256:source",
          "build_timestamp_utc": "2026-12-29T00:00:00+00:00",
          "api_protocol_version": "1.0",
          "database_schema_version": "0",
          "document_set_revision": "2.1",
          "dependency_lock_hash": "sha256:dependencies"
        }
        """;
}
