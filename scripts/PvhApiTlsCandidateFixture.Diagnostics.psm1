Set-StrictMode -Version Latest
function Get-PvhApiSchemaSessionPreamble {
 [CmdletBinding()]
 param([Parameter(Mandatory)][string]$Database)
 if($Database -cnotmatch '^PVHBackupSrc_[a-f0-9]{32}$' -or $Database -ceq 'PVHBackupSrc_00000000000000000000000000000000'){throw 'SCHEMA_DATABASE_DENIED'}
 return @"
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET QUOTED_IDENTIFIER ON;
IF DB_NAME() IS NULL OR DATALENGTH(DB_NAME())<>DATALENGTH(N'$Database') OR DB_NAME() COLLATE Latin1_General_100_BIN2<>N'$Database' THROW 51000,'Fixture identity',1;
IF ISNULL(CONVERT(int,SESSIONPROPERTY('ANSI_NULLS')),-1)<>1 OR
   ISNULL(CONVERT(int,SESSIONPROPERTY('ANSI_PADDING')),-1)<>1 OR
   ISNULL(CONVERT(int,SESSIONPROPERTY('ANSI_WARNINGS')),-1)<>1 OR
   ISNULL(CONVERT(int,SESSIONPROPERTY('ARITHABORT')),-1)<>1 OR
   ISNULL(CONVERT(int,SESSIONPROPERTY('CONCAT_NULL_YIELDS_NULL')),-1)<>1 OR
   ISNULL(CONVERT(int,SESSIONPROPERTY('NUMERIC_ROUNDABORT')),-1)<>0 OR
   ISNULL(CONVERT(int,SESSIONPROPERTY('QUOTED_IDENTIFIER')),-1)<>1
    THROW 51000,'Fixture session options',1;
SELECT 'PVH_API_SESSION_OPTIONS_OK';
GO
"@ + "`n"
}
function Get-PvhApiFixtureSqlDiagnostic {
 [CmdletBinding()]
 param(
  [Parameter(Mandatory)][int]$ExitCode,
  [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
  [Parameter(Mandatory)][ValidateSet('SCHEMA_APPLY','LOGIN_CREATE','USER_CREATE','FINGERPRINT','ROLLBACK_USER','ROLLBACK_LOGIN')][string]$Phase,
  [ValidateSet('','PVH_API_SESSION_OPTIONS_OK','API_LOGIN_CREATED','API_USER_CREATED','API_USER_REMOVED','API_LOGIN_REMOVED')][string]$ExpectedMarker=''
 )
 $result=[ordered]@{Phase=$Phase;Category='SQL_FAILURE_OTHER';ErrorNumber=$null;Marker=$false}
 if($Text.Length -gt 65536){$result.Category='OUTPUT_LIMIT';return [pscustomobject]$result}
 $markers=if($ExpectedMarker){@($Text -split '\r?\n' |Where-Object {$_.Trim() -ceq $ExpectedMarker}).Count}else{0}
 $result.Marker=($markers -eq 1)
 $numbers=@([regex]::Matches($Text,'(?m)^\s*Msg ([1-9][0-9]{0,4}), Level (?:1[1-9]|2[0-5]), State [0-9]{1,3}(?:,|\s*$)')|ForEach-Object{[int]$_.Groups[1].Value}|Sort-Object -Unique)
 if($ExitCode -eq 0){
  if($numbers.Count -gt 0 -or $Text -match '(?im)^\s*Sqlcmd:\s*Error:'){$result.Category='EXIT_ERROR_CONFLICT'}
  elseif($ExpectedMarker -and $markers -eq 0){$result.Category='MARKER_MISSING'}
  elseif($ExpectedMarker -and $markers -ne 1){$result.Category='MARKER_AMBIGUOUS'}
  else{$result.Category='ACCEPTED'}
  return [pscustomobject]$result
 }
 if($numbers.Count -gt 1){$result.Category='SQL_MULTIPLE';return [pscustomobject]$result}
 if($numbers.Count -eq 1){
  $map=@{1934='SQL_SET_OPTIONS';102='SQL_SYNTAX';156='SQL_SYNTAX';207='SQL_SCHEMA_OBJECT';208='SQL_SCHEMA_OBJECT';2714='SQL_SCHEMA_EXISTS';3728='SQL_SCHEMA_CONSTRAINT';3701='SQL_SCHEMA_OBJECT';15248='SQL_RENAME';547='SQL_CONSTRAINT';2601='SQL_DUPLICATE';2627='SQL_DUPLICATE';229='SQL_PERMISSION';262='SQL_PERMISSION';15151='SQL_PERMISSION';18456='SQL_AUTH';4060='SQL_DATABASE';50001='SQL_MIGRATION_GUARD';51000='SQL_FIXTURE_GUARD'}
  if($map.ContainsKey($numbers[0])){$result.Category=$map[$numbers[0]];$result.ErrorNumber=$numbers[0]}
  else{$result.Category='SQL_OTHER'}
 }elseif($Text -match '(?im)^\s*Sqlcmd:\s*Error:'){$result.Category='SQLCMD_ERROR'}
 return [pscustomobject]$result
}
Export-ModuleMember -Function Get-PvhApiSchemaSessionPreamble,Get-PvhApiFixtureSqlDiagnostic