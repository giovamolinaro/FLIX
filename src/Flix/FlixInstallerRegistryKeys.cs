namespace Flix;

/// <summary>Chiavi di registrazione installer allineate a Inno Setup AppId.</summary>
internal static class FlixInstallerRegistryKeys
{
    /// <summary>GUID AppId Inno (senza parentesi graffe).</summary>
    internal const string InnoAppIdGuid = "B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C";

    internal const string UninstallKeyPrefix = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
    internal const string UninstallKeySuffix = "_is1";

    internal static string CanonicalUninstallRegistryKey =>
        UninstallKeyPrefix + "{" + InnoAppIdGuid + "}" + UninstallKeySuffix;

    internal static string UnbracedFlixUninstallRegistryKey =>
        UninstallKeyPrefix + InnoAppIdGuid + UninstallKeySuffix;

    internal static string DoubleOpenBraceFlixUninstallRegistryKey =>
        UninstallKeyPrefix + "{{" + InnoAppIdGuid + "}" + UninstallKeySuffix;

    internal static string DoubleCloseBraceFlixUninstallRegistryKey =>
        UninstallKeyPrefix + "{" + InnoAppIdGuid + "}}" + UninstallKeySuffix;

    internal static string WrongSuffixFlixUninstallRegistryKey =>
        UninstallKeyPrefix + "{" + InnoAppIdGuid + "}_is2";

    internal static string WrongGuidFlixUninstallRegistryKey =>
        UninstallKeyPrefix + "{11111111-2222-3333-4444-555555555555}" + UninstallKeySuffix;

    internal static bool IsCanonicalUninstallRegistryKey(string? key) =>
        key != null
        && key.Equals(CanonicalUninstallRegistryKey, StringComparison.OrdinalIgnoreCase);

    /// <summary>Contratto produttivo: solo il percorso canonico FLIX, senza trim o percorsi generici.</summary>
    internal static bool TryRequireCanonicalUninstallRegistryKey(string? key, out string normalized, out string error)
    {
        normalized = key ?? "";
        error = "";
        if (string.IsNullOrEmpty(key))
        {
            error = "Chiave uninstall installer FLIX obbligatoria assente.";
            return false;
        }

        if (!key.Equals(key.Trim(), StringComparison.Ordinal))
        {
            error = "Chiave uninstall FLIX non canonica: spazi o caratteri aggiuntivi.";
            return false;
        }

        if (!IsCanonicalUninstallRegistryKey(key))
        {
            error = DescribeInvalidUninstallKey(key);
            return false;
        }

        normalized = CanonicalUninstallRegistryKey;
        return true;
    }

    internal static bool UninstallRegistryKeysMatch(string? stored, string? cli, out string error)
    {
        error = "";
        if (!TryRequireCanonicalUninstallRegistryKey(cli, out string cliNormalized, out string cliError))
        {
            error = cliError;
            return false;
        }

        if (!TryRequireCanonicalUninstallRegistryKey(stored, out string storedNormalized, out string storedError))
        {
            error = "Stato transazione con chiave uninstall non valida: " + storedError;
            return false;
        }

        if (!cliNormalized.Equals(storedNormalized, StringComparison.OrdinalIgnoreCase))
        {
            error = "La chiave uninstall del CLI non coincide con quella memorizzata nella transazione.";
            return false;
        }

        return true;
    }

    static string DescribeInvalidUninstallKey(string key)
    {
        if (key.Equals(UnbracedFlixUninstallRegistryKey, StringComparison.OrdinalIgnoreCase))
            return "Chiave uninstall FLIX non canonica: mancano le parentesi graffe sul GUID AppId.";
        if (key.Equals(DoubleOpenBraceFlixUninstallRegistryKey, StringComparison.OrdinalIgnoreCase)
            || key.StartsWith(UninstallKeyPrefix + "{{", StringComparison.OrdinalIgnoreCase))
            return "Chiave uninstall FLIX non canonica: doppia graffa iniziale sul GUID AppId.";
        if (key.Equals(DoubleCloseBraceFlixUninstallRegistryKey, StringComparison.OrdinalIgnoreCase))
            return "Chiave uninstall FLIX non canonica: doppia graffa finale sul GUID AppId.";
        if (!key.StartsWith(UninstallKeyPrefix, StringComparison.OrdinalIgnoreCase))
            return "Chiave uninstall FLIX non canonica: percorso registry non previsto.";
        if (!key.EndsWith(UninstallKeySuffix, StringComparison.OrdinalIgnoreCase))
            return "Chiave uninstall FLIX non canonica: suffisso atteso _is1.";
        if (!key.Contains(InnoAppIdGuid, StringComparison.OrdinalIgnoreCase))
            return "Chiave uninstall FLIX non canonica: GUID AppId differente.";
        if (key.Contains(InnoAppIdGuid, StringComparison.OrdinalIgnoreCase)
            && !key.Contains("{" + InnoAppIdGuid + "}", StringComparison.OrdinalIgnoreCase))
            return "Chiave uninstall FLIX non canonica: parentesi graffe sul GUID non conformi.";
        if (!key.Equals(key.Trim(), StringComparison.Ordinal))
            return "Chiave uninstall FLIX non canonica: spazi o caratteri aggiuntivi.";
        return "Chiave uninstall FLIX non canonica: non coincide con il percorso previsto da AppId Inno.";
    }
}

/// <summary>Helper esplicitamente separati per test con store simulati (non usare nel percorso installer produttivo).</summary>
internal static class FlixInstallerRegistryKeysTestSupport
{
    internal const string SimulatedGenericUninstallKey =
        @"Software\FlixTests\Uninstall\{bbbbbbbb-cccc-dddd-eeee-ffffffffffff}_is1";

    internal static bool TryValidateSimulatedUninstallRegistryKey(string? key, out string normalized, out string error)
    {
        normalized = key ?? "";
        error = "";
        if (string.IsNullOrWhiteSpace(normalized))
        {
            error = "Chiave simulata assente.";
            return false;
        }

        if (!normalized.StartsWith("Software\\", StringComparison.OrdinalIgnoreCase))
        {
            error = "Percorso uninstall simulato non valido.";
            return false;
        }

        if (!normalized.EndsWith("_is1", StringComparison.OrdinalIgnoreCase))
        {
            error = "Suffisso uninstall simulato non valido.";
            return false;
        }

        return true;
    }
}