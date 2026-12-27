Set-StrictMode -Version Latest
function Get-PvhSqlHealthLoginReceipt([string]$Phase,[int]$ExitCode,[string]$Stdout,[string]$Stderr){
 if($Phase -cnotin @('CREATE','ROLE')){return 'HEALTH_LOGIN_PHASE_INVALID'}
 if($Stdout.Length -gt 32768 -or $Stderr.Length -gt 32768 -or ($Stdout.Length+$Stderr.Length) -gt 32768){return 'HEALTH_LOGIN_OUTPUT_LIMIT'}
 if(($Stdout+$Stderr) -match '[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]'){return 'HEALTH_LOGIN_SQL_OTHER'}
 $marker=if($Phase -ceq 'CREATE'){'PVH_HEALTH_LOGIN_CREATED'}else{'PVH_HEALTH_ROLE_OK'}
 if($ExitCode -eq 0){
  if($Stdout.Trim() -ceq $marker -and [string]::IsNullOrWhiteSpace($Stderr)){return 'HEALTH_LOGIN_OK'}
  return 'HEALTH_LOGIN_MARKER_MISSING'
 }
 $known=@{102='SYNTAX';156='SYNTAX';15025='LOGIN_EXISTS';15118='PASSWORD_POLICY';15151='PERMISSION';15247='PERMISSION';15406='IMPERSONATION';15517='IMPERSONATION';18456='AUTH';18487='AUTH';18488='AUTH';4060='DATABASE';51001='CREATE_FENCE';51011='ROLE_FENCE';51012='ROLE_IDENTITY';51021='SYSADMIN';51022='DBCREATOR';51023='SECURITYADMIN';51024='CONTROL_SERVER';51025='ALTER_ANY_DATABASE';51026='CREATE_ANY_DATABASE';51027='DB_OWNER'}
 # SQLCMD header only, one exact complete header. Never return captured text, names, line, state or secret.
 $headers=@(($Stdout+[char]10+$Stderr) -split '\r?\n' | Where-Object{$_ -match '^\s*Msg\b'})
 if($headers.Count -ne 1 -or $headers[0] -cnotmatch '^Msg ([1-9][0-9]{1,4}), Level [0-9]{1,2}, State [0-9]{1,3}, Server [^\r\n]{1,256}, Line [1-9][0-9]{0,7}$'){return 'HEALTH_LOGIN_SQL_OTHER'}
 $number=[int]$Matches[1]
 if(!$known.ContainsKey($number) -or ($number -eq 51001 -and $Phase -cne 'CREATE') -or ($number -ge 51011 -and $Phase -cne 'ROLE')){return 'HEALTH_LOGIN_SQL_OTHER'}
 return ('HEALTH_LOGIN_'+$known[$number])
}
Export-ModuleMember -Function Get-PvhSqlHealthLoginReceipt
