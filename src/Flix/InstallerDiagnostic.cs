using System.IO;
using System.Text.Json;

namespace Flix;

internal static class InstallerDiagnostic
{
    internal static string ReportPath(FlixInstallRoots roots) =>
        Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), "installer-diagnostics.jsonl");

    internal static bool DiagnosticsWritesSuppressed =>
        string.Equals(Environment.GetEnvironmentVariable("FLIX_INSTALLER_DIAGNOSTICS_DISABLED"), "1", StringComparison.Ordinal);

    internal static void Append(FlixInstallRoots roots, string phase, string process, string arguments, int exitCode, bool success, string? detail = null)
    {
        if (DiagnosticsWritesSuppressed) return;
        try
        {
            Directory.CreateDirectory(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots));
            var entry = new Dictionary<string, object?>
            {
                ["utc"] = DateTimeOffset.UtcNow.ToString("O"),
                ["phase"] = phase,
                ["process"] = process,
                ["arguments"] = arguments,
                ["workingDirectory"] = roots.PayloadRoot,
                ["exitCode"] = exitCode,
                ["success"] = success,
                ["detail"] = detail,
                ["reportPath"] = ReportPath(roots)
            };
            File.AppendAllText(ReportPath(roots), JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}