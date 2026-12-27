using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace PVHSAUDE.Shared;

// Shared, bounded declaration parser. No SQL connection or external IO.
internal static class AsaasSqlConnectionValidation
{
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
