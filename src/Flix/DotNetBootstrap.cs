using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Flix;

internal enum DotNetRuntimeResolution
{
    CompatibleSystem,
    CompatiblePrivate,
    CompatibleSelfContained,
    Absent,
    Incompatible,
    InstallFailed
}

internal readonly record struct DotNetBootstrapPlan(
    DotNetRuntimeResolution Resolution,
    string? HostPath,
    string? DotNetRootX64,
    string? DotNetRoot,
    string Message,
    bool SimulatedAcquisition);

internal static class DotNetBootstrap
{
    static readonly Regex DesktopRuntimeLine = new(
        @"^Microsoft\.WindowsDesktop\.App\s+([\d.]+)",
        RegexOptions.Compiled | RegexOptions.Multiline);

    internal static string DescribeSystemRuntime()
    {
        string? programFiles = Environment.GetEnvironmentVariable("ProgramFiles");
        if (string.IsNullOrWhiteSpace(programFiles)) return "non rilevato.";
        string? host = FindSystemHost(programFiles, "10.0.0");
        return host == null
            ? "non rilevato."
            : "presente e compatibile (" + host + ").";
    }

    internal static bool IsSelfContainedDirectory(string payloadRoot)
    {
        string runtimeConfig = Path.Combine(payloadRoot, "Flix.runtimeconfig.json");
        if (!File.Exists(runtimeConfig)) return false;
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(runtimeConfig));
            if (!document.RootElement.TryGetProperty("runtimeOptions", out JsonElement runtimeOptions))
                return false;
            return TryReadDesktopFramework(runtimeOptions, out _, out _, out bool selfContained) && selfContained;
        }
        catch (JsonException) { return false; }
        catch (IOException) { return false; }
    }

    internal static DotNetBootstrapPlan Resolve(FlixInstallRoots roots, bool simulateAcquisitionOnly = true)
    {
        string runtimeConfig = Path.Combine(roots.PayloadRoot, "Flix.runtimeconfig.json");
        if (!File.Exists(runtimeConfig))
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.Absent, null, null, null,
                "Payload FLIX assente o incompleto: Flix.runtimeconfig.json mancante.", false);

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(runtimeConfig));
        if (!document.RootElement.TryGetProperty("runtimeOptions", out JsonElement runtimeOptions))
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.Incompatible, null, null, null,
                "Flix.runtimeconfig.json senza runtimeOptions.", false);
        if (!TryReadDesktopFramework(runtimeOptions, out string frameworkName, out string requestedVersion, out bool selfContained))
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.Incompatible, null, null, null,
                "Framework Microsoft.WindowsDesktop.App non dichiarato in Flix.runtimeconfig.json.", false);
        if (!frameworkName.Equals("Microsoft.WindowsDesktop.App", StringComparison.Ordinal))
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.Incompatible, null, null, null,
                "Framework richiesto non supportato: " + frameworkName, false);

        if (selfContained)
        {
            string bundled = Path.Combine(roots.PayloadRoot, "Flix.exe");
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.CompatibleSelfContained,
                File.Exists(bundled) ? bundled : null, null, null,
                "Runtime .NET " + requestedVersion + " incluso nel payload self-contained. Bootstrap non necessario.",
                false);
        }

        string? privateRoot = Path.Combine(FlixInstallLayout.PrivateRuntimeDirectory(roots));
        if (TryMatchRuntime(privateRoot, requestedVersion, out string? privateHost))
        {
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.CompatiblePrivate, privateHost,
                privateRoot, null, "Runtime privato compatibile.", false);
        }

        string? programFiles = Environment.GetEnvironmentVariable("ProgramFiles");
        string? systemHost = programFiles == null ? null : FindSystemHost(programFiles, requestedVersion);
        if (systemHost != null)
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.CompatibleSystem, systemHost, null, null,
                "Runtime di sistema compatibile.", false);

        if (simulateAcquisitionOnly)
        {
            return new DotNetBootstrapPlan(DotNetRuntimeResolution.Absent, null, null, null,
                "Runtime assente. Acquisizione non richiesta (simulazione).",
                true);
        }

        return new DotNetBootstrapPlan(DotNetRuntimeResolution.InstallFailed, null, null, null,
            "Runtime assente. Usare --bootstrap-dotnet --acquire o scripts/Launch-Flix.ps1 senza simulazione.", false);
    }

    internal static string FormatExplorerCommand(FlixInstallRoots roots, string executable, string format, string? simulatedPrivateHost)
    {
        string exe = Path.GetFullPath(executable);
        string dll = Path.Combine(Path.GetDirectoryName(exe) ?? roots.PayloadRoot, "Flix.dll");
        if (!string.IsNullOrWhiteSpace(simulatedPrivateHost))
            return Quote(Path.GetFullPath(simulatedPrivateHost)) + " " + Quote(dll) + " --convert-menu " + format + " --files \"%1\"";
        if (IsSelfContainedDirectory(roots.PayloadRoot) || IsSelfContainedDirectory(Path.GetDirectoryName(exe) ?? roots.PayloadRoot))
            return ContextMenuPreview.CommandLine(exe, format);
        var plan = Resolve(roots, simulateAcquisitionOnly: true);
        if (plan.Resolution == DotNetRuntimeResolution.CompatiblePrivate && !string.IsNullOrWhiteSpace(plan.HostPath))
            return Quote(plan.HostPath) + " " + Quote(dll) + " --convert-menu " + format + " --files \"%1\"";
        return ContextMenuPreview.CommandLine(exe, format);
    }

    static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";

    static bool TryReadDesktopFramework(JsonElement runtimeOptions, out string name, out string version, out bool selfContained)
    {
        name = "";
        version = "";
        selfContained = false;
        if (runtimeOptions.TryGetProperty("includedFrameworks", out JsonElement included)
            && included.ValueKind == JsonValueKind.Array
            && TryFindDesktopEntry(included, out name, out version))
        {
            selfContained = true;
            return true;
        }
        if (runtimeOptions.TryGetProperty("framework", out JsonElement single)
            && single.ValueKind == JsonValueKind.Object
            && TryReadFrameworkObject(single, out name, out version))
            return true;
        if (runtimeOptions.TryGetProperty("frameworks", out JsonElement frameworks)
            && frameworks.ValueKind == JsonValueKind.Array
            && TryFindDesktopEntry(frameworks, out name, out version))
            return true;
        return false;
    }

    static bool TryFindDesktopEntry(JsonElement array, out string name, out string version)
    {
        name = "";
        version = "";
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (!TryReadFrameworkObject(item, out string itemName, out string itemVersion)) continue;
            if (!itemName.Equals("Microsoft.WindowsDesktop.App", StringComparison.Ordinal)) continue;
            name = itemName;
            version = itemVersion;
            return true;
        }
        return false;
    }

    static bool TryReadFrameworkObject(JsonElement item, out string name, out string version)
    {
        name = "";
        version = "";
        if (item.ValueKind != JsonValueKind.Object) return false;
        if (!item.TryGetProperty("name", out JsonElement nameEl)) return false;
        if (!item.TryGetProperty("version", out JsonElement versionEl)) return false;
        name = nameEl.GetString() ?? "";
        version = versionEl.GetString() ?? "";
        return name.Length > 0 && version.Length > 0;
    }

    internal static bool TryAcquirePrivateRuntime(FlixInstallRoots roots, out string? error)
    {
        error = null;
        string runtimeConfig = Path.Combine(roots.PayloadRoot, "Flix.runtimeconfig.json");
        if (!File.Exists(runtimeConfig))
        {
            error = "Flix.runtimeconfig.json assente.";
            return false;
        }
        if (IsSelfContainedDirectory(roots.PayloadRoot))
        {
            error = "Payload self-contained: il runtime è già incluso. Acquisizione privata non necessaria.";
            return false;
        }
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(runtimeConfig));
        if (!document.RootElement.TryGetProperty("runtimeOptions", out JsonElement runtimeOptions)
            || !TryReadDesktopFramework(runtimeOptions, out _, out string requestedVersion, out _))
        {
            error = "Framework Microsoft.WindowsDesktop.App non dichiarato in Flix.runtimeconfig.json.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(requestedVersion)) requestedVersion = "10.0.0";
        string installDir = FlixInstallLayout.PrivateRuntimeDirectory(roots);
        bool created = !Directory.Exists(installDir);
        string? script = LocateInstallScript(roots);
        if (script == null)
        {
            error = "dotnet-install.ps1 non trovato nel payload né nel laboratorio.";
            return false;
        }
        Directory.CreateDirectory(installDir);
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(script);
        start.ArgumentList.Add("-Runtime");
        start.ArgumentList.Add("windowsdesktop");
        start.ArgumentList.Add("-Version");
        start.ArgumentList.Add(requestedVersion);
        start.ArgumentList.Add("-InstallDir");
        start.ArgumentList.Add(installDir);
        start.ArgumentList.Add("-Architecture");
        start.ArgumentList.Add("x64");
        start.ArgumentList.Add("-NoPath");
        using Process? process = Process.Start(start);
        if (process == null)
        {
            error = "Impossibile avviare dotnet-install.ps1.";
            if (created) CleanupCreatedRuntime(installDir);
            return false;
        }
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(600_000);
        if (process.ExitCode != 0)
        {
            error = "dotnet-install.ps1 exit " + process.ExitCode + ": " + stderr.Trim();
            if (created) CleanupCreatedRuntime(installDir);
            return false;
        }
        var verify = Resolve(roots, simulateAcquisitionOnly: false);
        if (verify.Resolution is DotNetRuntimeResolution.CompatiblePrivate or DotNetRuntimeResolution.CompatibleSystem)
            return true;
        error = verify.Message;
        if (created) CleanupCreatedRuntime(installDir);
        return false;
    }

    static void CleanupCreatedRuntime(string directory)
    {
        try
        {
            if (!Directory.Exists(directory)) return;
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return;
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attrs = File.GetAttributes(entry);
                if ((attrs & FileAttributes.ReparsePoint) != 0) return;
                if ((attrs & FileAttributes.Directory) != 0) CleanupCreatedRuntime(entry);
                else File.Delete(entry);
            }
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory, false);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static string? LocateInstallScript(FlixInstallRoots roots)
    {
        string[] candidates =
        [
            Path.Combine(roots.PayloadRoot, "scripts", "runtime", "dotnet-install.ps1"),
            Path.Combine(roots.PayloadRoot, "dotnet-install.ps1"),
            Path.Combine(AppContext.BaseDirectory, "scripts", "runtime", "dotnet-install.ps1"),
        ];
#if FLIX_LAB
        string? fromEnv = Environment.GetEnvironmentVariable("FLIX_DOTNET_INSTALL_SCRIPT");
        if (!string.IsNullOrWhiteSpace(fromEnv) && File.Exists(fromEnv)) return Path.GetFullPath(fromEnv);
#endif
        foreach (string candidate in candidates)
            if (File.Exists(candidate)) return candidate;
        return null;
    }

    internal static ProcessStartInfo BuildLaunch(string host, string dllPath, string[] forwardedArgs, DotNetBootstrapPlan plan)
    {
        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(dllPath) ?? Environment.CurrentDirectory
        };
        start.ArgumentList.Add(dllPath);
        foreach (string arg in forwardedArgs)
            start.ArgumentList.Add(arg);
        if (!string.IsNullOrEmpty(plan.DotNetRootX64))
        {
            start.Environment["DOTNET_ROOT_X64"] = plan.DotNetRootX64;
            start.Environment["DOTNET_ROOT"] = plan.DotNetRootX64;
        }
        return start;
    }

    internal static string[] ParseExplorerArguments(string[] args) =>
        args.Select(arg => arg).ToArray();

    static string? FindSystemHost(string programFiles, string requestedVersion)
    {
        string sharedRoot = Path.Combine(programFiles, "dotnet", "shared", "Microsoft.WindowsDesktop.App");
        if (!Directory.Exists(sharedRoot)) return null;
        foreach (string dir in Directory.EnumerateDirectories(sharedRoot))
        {
            string version = Path.GetFileName(dir);
            if (!Version.TryParse(version, out Version? found)) continue;
            if (!Version.TryParse(requestedVersion, out Version? requested)) continue;
            if (found.Major == requested.Major && found >= requested)
            {
                string host = Path.Combine(programFiles, "dotnet", "dotnet.exe");
                return File.Exists(host) ? host : null;
            }
        }
        return null;
    }

    static bool TryMatchRuntime(string runtimeRoot, string requestedVersion, out string? host)
    {
        host = null;
        if (!Directory.Exists(runtimeRoot)) return false;
        string candidate = Path.Combine(runtimeRoot, "dotnet.exe");
        if (!File.Exists(candidate)) return false;
        try
        {
            string output = RunShort(candidate, ["--list-runtimes"]);
            if (!output.Contains("Microsoft.WindowsDesktop.App", StringComparison.Ordinal)) return false;
            if (!Version.TryParse(requestedVersion, out Version? requested)) return false;
            foreach (Match match in DesktopRuntimeLine.Matches(output))
            {
                if (!Version.TryParse(match.Groups[1].Value, out Version? found)) continue;
                if (found.Major == requested.Major && found >= requested)
                {
                    host = candidate;
                    return true;
                }
            }
        }
        catch (IOException) { return false; }
        return false;
    }

    static string RunShort(string executable, string[] args)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using Process? process = Process.Start(start) ?? throw new IOException("Impossibile avviare " + executable);
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit(5000);
        return output;
    }
}