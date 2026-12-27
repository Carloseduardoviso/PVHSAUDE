# Pure metadata and cleanup state rules. No engine, SQL, network, filesystem effects.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$prior=Join-Path $PSScriptRoot 'PvhSqlHealthTrustFixture.Guards.psm1'
if((Get-FileHash -LiteralPath $prior).Hash -cne 'EDC3FA07555915260D417E6D9CCD17D6501885B12DEA535E54F1FCEF7815A2A5'){throw 'PVH_HEALTH_PRIOR_PIN'}
Import-Module $prior
function Test-PvhSqlHealthRuntimeMetadata([string]$Json){
 if([string]::IsNullOrEmpty($Json) -or $Json.Length -gt 32768){return $false}
 $doc=$null
 try{
  $options=[System.Text.Json.JsonDocumentOptions]::new();$options.MaxDepth=8
  $doc=[System.Text.Json.JsonDocument]::Parse($Json,$options);$root=$doc.RootElement
  if($root.ValueKind -ne [System.Text.Json.JsonValueKind]::Object){return $false}
  $fields=@('Test','Interval','Timeout','Retries','StartPeriod')
  $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
  foreach($p in $root.EnumerateObject()){
   if($p.Name -cnotin $fields -or !$names.Add($p.Name)){return $false}
  }
  # StartInterval was absent in the actual pinned engine metadata; no unobserved extra field accepted.
  if($names.Count -ne $fields.Count){return $false}
  $test=$root.GetProperty('Test')
  if($test.ValueKind -ne [System.Text.Json.JsonValueKind]::Array -or $test.GetArrayLength() -ne 2 -or
     $test[0].ValueKind -ne [System.Text.Json.JsonValueKind]::String -or $test[1].ValueKind -ne [System.Text.Json.JsonValueKind]::String -or
     $test[0].GetString() -cne 'CMD-SHELL' -or $test[1].GetString() -cne (Get-PvhSqlHealthCommand)){return $false}
  $expected=@{Interval='15000000000';Timeout='12000000000';Retries='10';StartPeriod='90000000000'}
  foreach($k in $expected.Keys){
   $v=$root.GetProperty($k)
   if($v.ValueKind -ne [System.Text.Json.JsonValueKind]::Number -or $v.GetRawText() -cne $expected[$k]){return $false}
  }
  return $true
 }catch{return $false}finally{if($doc){$doc.Dispose()}}
}
function Get-PvhSqlHealthCleanupAction([string]$Status,[bool]$Running,[bool]$BasicOwnershipVerified,[bool]$MountsVerified,[bool]$VolumesVerified,[bool]$RunningNetworkVerified){
 if(!$BasicOwnershipVerified -or !$MountsVerified -or !$VolumesVerified){return 'DENY'}
 if($Status -cin @('created','exited') -and !$Running){return 'REMOVE_STOPPED_OWNED'}
 if($Status -ceq 'running' -and $Running -and $RunningNetworkVerified){return 'REMOVE_RUNNING_OWNED'}
 return 'DENY'
}
Export-ModuleMember -Function Test-PvhSqlHealthRuntimeMetadata,Get-PvhSqlHealthCleanupAction
