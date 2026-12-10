using System.Text.RegularExpressions;

internal static class SqlPackagePolicy
{
    private static readonly RegexOptions Options =
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline;

    private static readonly Dictionary<string, string> Constraints = new(StringComparer.Ordinal)
    {
        ["AsaasEventoWebhook"] = "CK_AsaasEvento_Ambiente",
        ["AsaasCobrancaVinculo"] = "CK_AsaasCobranca_Ambiente",
        ["AsaasClienteVinculo"] = "CK_AsaasCliente_Ambiente",
        ["AsaasBaixaFinanceira"] = "CK_AsaasBaixa_Ambiente"
    };

    internal static bool IsAllowed(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return false;
        var noComments = Regex.Replace(sql, @"(?m)^\s*--[^\r\n]*", "");
        var noStrings = Regex.Replace(noComments, @"N?'(?:''|[^'])*'", "''");

        var operations = Regex.Matches(noStrings,
            @"\b(?:ALTER\s+TABLE|CREATE\s+TABLE|DROP\s+TABLE|TRUNCATE\s+TABLE|DELETE\s+FROM|UPDATE|MERGE|EXEC(?:UTE)?|INSERT\s+INTO|CREATE\s+DATABASE|DROP\s+DATABASE|BACKUP\s+DATABASE)\b",
            Options);
        if (operations.Count != 10)
            return false;

        var alters = Regex.Matches(noStrings, @"\bALTER\s+TABLE\s+\[([^\]]+)\]", Options);
        if (alters.Count != 4 || Constraints.Keys.Any(table =>
            alters.Count(match => match.Groups[1].Value == table) != 1))
            return false;

        var dynamicAlter = Regex.Matches(noComments,
            @"\bEXEC\s*\(\s*N'ALTER\s+TABLE\s+\[([^\]]+)\]\s+ADD\s+CONSTRAINT\s+\[([^\]]+)\]",
            Options);
        if (dynamicAlter.Count != 4 || Constraints.Any(item =>
            dynamicAlter.Count(match => match.Groups[1].Value == item.Key &&
                                        match.Groups[2].Value == item.Value) != 1))
            return false;

        var inserts = Regex.Matches(noStrings, @"\bINSERT\s+INTO\s+\[([^\]]+)\]", Options);
        var creates = Regex.Matches(noStrings, @"\bCREATE\s+TABLE\s+\[([^\]]+)\]", Options);
        return inserts.Count == 1 &&
               inserts[0].Groups[1].Value == "__EFMigrationsHistory" &&
               creates.Count == 1 &&
               creates[0].Groups[1].Value == "AsaasAmbienteBanco";
    }
}
