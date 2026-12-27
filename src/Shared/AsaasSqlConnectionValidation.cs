using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace PVHSAUDE.Shared;

// Shared, bounded declaration parser. No SQL connection or external IO.
internal static class AsaasSqlConnectionValidation
{
    private static readonly HashSet<string> ForbiddenOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        "AttachDBFilename", "FailoverPartner", "HostNameInCertificate",
        "ServerCertificate", "NetworkLibrary", "UserInstance", "ServerSPN",
        "FailoverPartnerSPN"
    };

    internal static bool AlvoDeclaradoValido(string? server,string? database)=>
        server is {Length:>0 and <=256} && server.Trim()==server && !server.Any(char.IsControl) &&
        !server.StartsWith("(localdb)",StringComparison.OrdinalIgnoreCase) &&
        database is {Length:>0 and <=128} && database.Trim()==database && !database.Any(char.IsControl) &&
        !new[]{"master","model","msdb","tempdb"}.Contains(database,StringComparer.OrdinalIgnoreCase) &&
        !database.StartsWith("PVHSAUDE_AsaasProductionTeste_",StringComparison.OrdinalIgnoreCase) &&
        !database.Contains("sandbox",StringComparison.OrdinalIgnoreCase) &&
        !database.Contains("homolog",StringComparison.OrdinalIgnoreCase);

    internal static bool AlvoSqlValido(SqlConnectionStringBuilder sql,string? server,string? database)=>
        AlvoDeclaradoValido(server,database) && sql.DataSource==server && sql.InitialCatalog==database &&
        !sql.Keys.Cast<string>().Any(key=>sql.ShouldSerialize(key) &&
            ForbiddenOverrides.Contains(string.Concat(key.Where(char.IsLetterOrDigit)))) &&
        !sql.PersistSecurityInfo;

    internal static bool IdentidadeSqlValida(SqlConnectionStringBuilder sql)
    {
        var user=sql.UserID;var secret=sql.Password;
        return sql.Authentication==SqlAuthenticationMethod.NotSpecified &&
            (sql.IntegratedSecurity?string.IsNullOrEmpty(user)&&string.IsNullOrEmpty(secret):
                user is {Length:>0 and <=128}&&user.Trim()==user&&!user.Any(char.IsControl)&&
                !string.Equals(user,"sa",StringComparison.OrdinalIgnoreCase)&&
                !string.IsNullOrWhiteSpace(secret)&&secret.Length<=1024);
    }

    internal static bool TryOperationalTarget(string? value,string? server,string? database,out SqlConnectionStringBuilder? sql)
    {
        sql=null;
        if(!TryParseConnection(value,out var parsed)||parsed is null||!AlvoSqlValido(parsed,server,database)||
            !TlsSqlValido(parsed)||!IdentidadeSqlValida(parsed))return false;
        sql=parsed;return true;
    }
    internal static bool TlsSqlValido(SqlConnectionStringBuilder sql)=>
        sql.ShouldSerialize("Encrypt")&&sql.ShouldSerialize("TrustServerCertificate")&&!sql.TrustServerCertificate&&
        (sql.Encrypt.Equals(SqlConnectionEncryptOption.Mandatory)||sql.Encrypt.Equals(SqlConnectionEncryptOption.Strict));

    internal static bool TryParseConnection(string? value,out SqlConnectionStringBuilder? sql)
    {
        sql=null;
        if(value is not {Length:>0 and <=8192}||value.Any(char.IsControl))return false;
        try
        {
            // The BCL parses the complete string. The bounded tokenizer only
            // counts explicit top-level entries so duplicate exact keys or
            // synonymous SQL keys cannot silently become last-one-wins.
            var entryCount=CountEntries(value);
            if(entryCount is <1 or >64)return false;
            var raw=new DbConnectionStringBuilder{ConnectionString=value};
            if(raw.Count!=entryCount)return false;
            var parsed=new SqlConnectionStringBuilder(value);
            if(parsed.Keys.Cast<string>().Count(parsed.ShouldSerialize)!=entryCount)return false;
            sql=parsed;return true;
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or FormatException or NotSupportedException)
        {return false;}
    }

    private static int CountEntries(string value)
    {
        // Delimiters inside quoted values are not connection-property
        // separators. The BCL below performs all semantic parsing.
        int count=0,start=0;
        char quote='\0';
        for(int i=0;i<value.Length;i++)
        {
            var c=value[i];
            if(quote!='\0')
            {
                if(c==quote)
                {
                    if(i+1<value.Length&&value[i+1]==quote){i++;continue;}
                    quote='\0';
                }
                continue;
            }
            if(c is '\'' or '"'){quote=c;continue;}
            if(c==';')
            {
                if(!value.AsSpan(start,i-start).Trim().IsEmpty)count++;
                start=i+1;
            }
        }
        if(quote!='\0')return -1;
        if(!value.AsSpan(start).Trim().IsEmpty)count++;
        return count;
    }
}
