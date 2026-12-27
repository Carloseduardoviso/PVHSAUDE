$ErrorActionPreference='Stop'
$module=Join-Path $PSScriptRoot 'PvhSqlHealthTrustFixture.LoginDiagnosticV4.psm1'
if(!(Test-Path -LiteralPath $module -PathType Leaf)){Write-Host 'RED_FEATURE_MISSING: PvhSqlHealthTrustFixture.LoginDiagnosticV4';exit 1}
Import-Module $module -Force
$script:n=0
function Check([bool]$ok,[string]$name){if(!$ok){throw "ASSERTION_FAILED $name"};$script:n++}
function Case([string]$phase,[int]$code,[string]$out,[string]$err,[string]$expected){
 $r=Get-PvhSqlHealthLoginReceipt $phase $code $out $err
 Check ($r -is [string] -and $r -ceq $expected) ('receipt '+$phase+' '+$expected)
}
Case CREATE 0 "PVH_HEALTH_LOGIN_CREATED`r`n" '' HEALTH_LOGIN_OK
Case ROLE 0 'PVH_HEALTH_ROLE_OK' '' HEALTH_LOGIN_OK
Case CREATE 0 'PVH_HEALTH_ROLE_OK' '' HEALTH_LOGIN_MARKER_MISSING
Case ROLE 0 'PVH_HEALTH_LOGIN_CREATED' '' HEALTH_LOGIN_MARKER_MISSING
Case ROLE 0 'PVH_HEALTH_ROLE_OK' 'warning' HEALTH_LOGIN_MARKER_MISSING
Case ROLE 1 'PVH_HEALTH_ROLE_OK' '' HEALTH_LOGIN_SQL_OTHER
Case ROLE 0 'PVH_HEALTH_ROLE_OK extra' '' HEALTH_LOGIN_MARKER_MISSING
Case ROLE 0 "PVH_HEALTH_ROLE_OK`nPVH_HEALTH_ROLE_OK" '' HEALTH_LOGIN_MARKER_MISSING
Case CREATE 0 '' '' HEALTH_LOGIN_MARKER_MISSING
Case OTHER 0 'PVH_HEALTH_ROLE_OK' '' HEALTH_LOGIN_PHASE_INVALID
$known=@{102='SYNTAX';156='SYNTAX';15025='LOGIN_EXISTS';15118='PASSWORD_POLICY';15151='PERMISSION';15247='PERMISSION';15406='IMPERSONATION';15517='IMPERSONATION';18456='AUTH';18487='AUTH';18488='AUTH';4060='DATABASE';51001='CREATE_FENCE';51011='ROLE_FENCE';51012='ROLE_IDENTITY';51021='SYSADMIN';51022='DBCREATOR';51023='SECURITYADMIN';51024='CONTROL_SERVER';51025='ALTER_ANY_DATABASE';51026='CREATE_ANY_DATABASE';51027='DB_OWNER'}
foreach($number in $known.Keys){
 $phase=if($number -eq 51001){'CREATE'}else{'ROLE'}
 $header="Msg $number, Level 16, State 1, Server synthetic, Line 3"
 Case $phase 1 '' ($header+[char]10+'opaque secret NEVER_OUTPUT') ('HEALTH_LOGIN_'+$known[$number])
}
Case ROLE 1 '' 'Msg 99999, Level 16, State 1, Server fake, Line 1' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 '' 'prefix Msg 51021, Level 16, State 1, Server fake, Line 1' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 '' 'Msg 51021, Level x, State 1' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 '' 'Msg 51021, Level 16, State 1, Server fake, Line 1 extra' HEALTH_LOGIN_SQL_OTHER
Case CREATE 1 '' 'Msg 51021, Level 16, State 1, Server fake, Line 1' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 '' 'Msg 51001, Level 16, State 1, Server fake, Line 1' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 'Msg 51021, Level 16, State 1, Server fake, Line 1' 'Msg 99999, Level 16, State 1, Server fake, Line 1' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 'Msg 51021, Level 16, State 1, Server fake, Line 1' 'Msg 51022, Level 16, State 1, Server fake, Line 1' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 'Msg 51021, Level 16, State 1, Server fake, Line 1' 'Msg broken' HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 '' ('x'*32769) HEALTH_LOGIN_OUTPUT_LIMIT
Case ROLE 1 ('x'*17000) ('z'*16000) HEALTH_LOGIN_OUTPUT_LIMIT
Case ROLE 1 '' "Msg 51021, Level 16, State 1, Server fake, Line 1$([char]0)" HEALTH_LOGIN_SQL_OTHER
Case ROLE 1 '' 'unique-private-secret-not-SQL' HEALTH_LOGIN_SQL_OTHER
Write-Host "LOGIN_DIAGNOSTIC_CHECKS=$script:n"
