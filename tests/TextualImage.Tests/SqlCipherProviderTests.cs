using System.Diagnostics;

namespace TextualImage.Tests;

public sealed class SqlCipherProviderTests
{
    [Fact]
    public async Task SqlCipher_EncryptsNativeDatabaseAndRejectsWrongKey()
    {
        var repositoryRoot = FindRepositoryRoot();
        var probeAssembly = Path.Combine(
            repositoryRoot,
            "tools",
            "TextualImage.SqlCipherProbe",
            "bin",
            "Debug",
            "net10.0",
            "TextualImage.SqlCipherProbe.dll");
        Assert.True(File.Exists(probeAssembly), $"SQLCipher probe assembly was not built: {probeAssembly}");

        var temporaryDirectory = Path.Combine(Path.GetTempPath(), $"textual-image-sqlcipher-{Guid.NewGuid():N}");
        Directory.CreateDirectory(temporaryDirectory);
        try
        {
            var startInfo = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add(probeAssembly);
            startInfo.ArgumentList.Add(Path.Combine(temporaryDirectory, "encrypted.db"));

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start the SQLCipher provider probe.");
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            await Task.WhenAll(process.WaitForExitAsync(), standardOutput, standardError);
            var outputText = await standardOutput;
            var errorText = await standardError;

            Assert.True(
                process.ExitCode == 0,
                $"SQLCipher probe failed with exit code {process.ExitCode}.{Environment.NewLine}{outputText}{Environment.NewLine}{errorText}");
            Assert.Contains("SQLCipher 4.6.1", outputText, StringComparison.Ordinal);
            Assert.Contains("encrypted header verified", outputText, StringComparison.Ordinal);
            Assert.Contains("wrong-key read rejected", outputText, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(temporaryDirectory))
            {
                Directory.Delete(temporaryDirectory, recursive: true);
            }
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TextualImage.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find the solution root from the test output directory.");
    }
}
