# Config-only, synthetic structural fixture. Explicitly never connects to a Docker Engine.
param([Parameter(Mandatory)][switch]$RunSyntheticConfigOnly)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if(!$RunSyntheticConfigOnly){throw 'PVH_COMPOSE_CONFIG_SCOPE'}
$w='C:\Users\Carlos Eduardo\AppData\Local\RAC-Viso-Worktrees\PVH-TLS-ComposeStructural-2ccbced'
$private='C:\Users\Carlos Eduardo\AppData\Local'
$fixture=Join-Path $w 'tests\PvhTlsComposeStructuralFixture'
$module=Join-Path $w 'scripts\PvhTlsComposeStructuralValidator.NormalizedV2.psm1'
$test=Join-Path $w 'scripts\Test-PvhTlsComposeStructuralValidator.NormalizedV2.ps1'
$compose='C:\Program Files\Docker\Docker\resources\cli-plugins\docker-compose.exe'
$pins=[ordered]@{
 'base.compose.yaml.INERT'='1531F03029DD1A2FB923B59A1B5690C5BA428622F45D26173B54D6D928EFE113'
 'Dockerfile.invalid'='A08C41852D103C28185AFBCD56CAB757D72F6A18FCB4D4FA20E5DF5B8463CF22'
 'fixture.env.INERT'='95902D9FD931CFFA8F855430AA137AFC698A9175EDE6CE1B474FCBD8D339A4E7'
 'health-only.fixture'='C7040C92350B233E353186E13AE8978408F29933E3D694A4C0467A3E7A5B4FDC'
 'leaf.crt.fixture'='7FD15D892B1BF6D551B6A43012D7ACC2B75082C33A2370B8FF491CF34A507EE0'
 'leaf.key.fixture'='8AD46172018FBFA2B113F894922792A09320201E9A03CFD32FC2DC641B229F5C'
 'mssql.conf.fixture'='1413DB1EF3E2CB4500AA16693149C9365FEA5D56E079B4D3E36601FDD969BBA3'
 'normalized-baseline.json'='B440C45948589EE89ADE07F60B91BC4293BDA05C814A49EBC93D226249B865D0'
 'normalized-candidate.json'='BCC575B945D175E68B96CE91660DED1AEBC0F5521F9D2DAD3465CA7267BCF9D2'
 'overlay.compose.yaml.INERT'='5FFB4DE2FE01B1C24691C85524C54FD64CFB03BD81A518DA8599A39E663C85A7'
}
if((Get-FileHash -LiteralPath $compose).Hash -cne '6E1408A97665F7AF886F6E84F9014968D7051BF617F45456EE731DCCC0969A22' -or
   (Get-FileHash -LiteralPath $module).Hash -cne '3CC46993314F89EAEEB36764655A3F7EED1428673BCFFA5C9671B441F97CCD7D' -or
   (Get-FileHash -LiteralPath $test).Hash -cne 'A8CE3B6D090D81B2A03807E323E2343593CE633F9FD35F54C5B4102C48EBE1EB'){throw 'PVH_COMPOSE_CONFIG_PIN'}
$folder=Get-Item -LiteralPath $fixture -Force
if(!$folder.PSIsContainer -or $folder.FullName -cne $fixture -or ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'PVH_COMPOSE_CONFIG_FIXTURE'}
$entries=@(Get-ChildItem -LiteralPath $fixture -Force)
if($entries.Count -ne $pins.Count){throw 'PVH_COMPOSE_CONFIG_FIXTURE'}
foreach($e in $entries){
 if($e.PSIsContainer -or ($e.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $e.Name -cnotin $pins.Keys -or
    (Get-FileHash -LiteralPath $e.FullName).Hash -cne $pins[$e.Name]){throw 'PVH_COMPOSE_CONFIG_PIN'}
}
$revisedOverlay=[IO.Path]::GetFullPath((Join-Path $w 'tests/PvhTlsComposeStructuralFixtureRevision/overlay.explicit-empty.yaml.INERT'))
$revisionPin='F0F131D112BD13498027367FC0B9C7DB02ED22EE465764F475477BBDEFB955A3'
$revisionFolder=Get-Item -LiteralPath (Split-Path -Parent $revisedOverlay) -Force
$revisionFile=Get-Item -LiteralPath $revisedOverlay -Force
if(!$revisionFolder.PSIsContainer -or ($revisionFolder.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
   $revisionFile.PSIsContainer -or ($revisionFile.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
   $revisionFile.FullName -cne $revisedOverlay -or (Get-FileHash -LiteralPath $revisedOverlay).Hash -cne $revisionPin){throw 'PVH_COMPOSE_CONFIG_REVISION_PIN'}
# Keep the original pinned overlay unchanged; the synthetic revision changes exactly two command declarations.
$originalOverlay=[IO.File]::ReadAllText((Join-Path $fixture 'overlay.compose.yaml.INERT'))
$revisedText=[IO.File]::ReadAllText($revisedOverlay)
if(([regex]::Matches($originalOverlay,[regex]::Escape('command: !reset []'))).Count -ne 2 -or
   $originalOverlay.Replace('command: !reset []','command: []') -cne $revisedText){throw 'PVH_COMPOSE_CONFIG_REVISION_SCOPE'}
$legacyModule=Join-Path $w 'scripts/PvhTlsComposeStructuralValidator.psm1'
$legacyTest=Join-Path $w 'scripts/Test-PvhTlsComposeStructuralValidator.ps1'
if((Get-FileHash -LiteralPath $legacyModule).Hash -cne '820968E9845B1D89693E5DDD879A34CF8E5260B32860E46F00136A35BC127443' -or
   (Get-FileHash -LiteralPath $legacyTest).Hash -cne 'CBD411BF2042C2FE6D20ACE903FDB33B2DC6EE818071D8926FB8CFE0A2CBD935'){throw 'PVH_COMPOSE_CONFIG_LEGACY_PIN'}
$normalizedPins=[ordered]@{
 'normalized-baseline-v2.json'='E5FA842113225876DCFCEE7F23F4D3B24B061BF84D40FA760FD4EB436ADA422B'
 'normalized-candidate-v2.json'='368ABA42141F741FD28A315B530195704F34F7CF089265B4B57DFE45B8789597'
}
foreach($name in $normalizedPins.Keys){
 $file=Get-Item -LiteralPath (Join-Path $revisionFolder.FullName $name) -Force
 if($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    $file.FullName -cne (Join-Path $revisionFolder.FullName $name) -or
    (Get-FileHash -LiteralPath $file.FullName).Hash -cne $normalizedPins[$name]){throw 'PVH_COMPOSE_CONFIG_NORMALIZED_PIN'}
}
Import-Module $module -Force
function Invoke-ConfigOnly([string]$project,[string]$envFile,[bool]$overlay,[string]$shellRoot,[string]$run){
 # Direct, pinned Compose plugin executable (standalone invocation), not docker.exe.
 # No ambient environment, Docker context, credentials, .env, or daemon endpoint.
 $args=@('--project-name','pvh_tls_structural_fixture','--project-directory',$project,'--env-file',$envFile,'-f',(Join-Path $project 'base.compose.yaml.INERT'))
 if($overlay){$args+=@('-f',(Join-Path $project 'overlay.compose.yaml.INERT'))}
 $args+=@('config','--format','json')
 $info=[Diagnostics.ProcessStartInfo]::new()
 $info.FileName=$compose;$info.WorkingDirectory=$project;$info.UseShellExecute=$false
 $info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
 $info.StandardOutputEncoding=[Text.UTF8Encoding]::new($false,$true)
 $info.StandardErrorEncoding=[Text.UTF8Encoding]::new($false,$true)
 foreach($arg in $args){$info.ArgumentList.Add($arg)}
 $info.Environment.Clear()
 $safe=[ordered]@{
  SystemRoot='C:\Windows';WINDIR='C:\Windows';PATH='C:\Windows\System32'
  TEMP=$shellRoot;TMP=$shellRoot;HOME=$shellRoot;USERPROFILE=$shellRoot;APPDATA=$shellRoot;LOCALAPPDATA=$shellRoot
  DOCKER_CONFIG=(Join-Path $shellRoot 'docker-config')
  DOCKER_HOST=('npipe:////./pipe/pvh-compose-no-engine-'+$run)
  COMPOSE_DISABLE_ENV_FILE='1';COMPOSE_ANSI='never';COMPOSE_PROGRESS='plain'
 }
 foreach($key in $safe.Keys){$info.Environment[$key]=[string]$safe[$key]}
 $p=[Diagnostics.Process]::new();$p.StartInfo=$info
 $started=$false
 try{
  if(!$p.Start()){throw 'PVH_COMPOSE_CONFIG_PROCESS'};$started=$true
  $ob=[char[]]::new(4096);$eb=[char[]]::new(4096)
  $out=[Text.StringBuilder]::new();$err=[Text.StringBuilder]::new()
  $ot=$p.StandardOutput.ReadAsync($ob,0,$ob.Length);$et=$p.StandardError.ReadAsync($eb,0,$eb.Length)
  $doneOut=$false;$doneErr=$false;$timer=[Diagnostics.Stopwatch]::StartNew()
  while(!$doneOut -or !$doneErr -or !$p.HasExited){
   if($timer.ElapsedMilliseconds -gt 15000){throw 'PVH_COMPOSE_CONFIG_TIMEOUT'}
   if(!$doneOut -and $ot.IsCompleted){
    $n=$ot.GetAwaiter().GetResult()
    if($n -eq 0){$doneOut=$true}else{
     if($out.Length+$n -gt 131072){throw 'PVH_COMPOSE_CONFIG_OUTPUT_LIMIT'}
     $null=$out.Append($ob,0,$n);$ot=$p.StandardOutput.ReadAsync($ob,0,$ob.Length)
    }
   }
   if(!$doneErr -and $et.IsCompleted){
    $n=$et.GetAwaiter().GetResult()
    if($n -eq 0){$doneErr=$true}else{
     if($err.Length+$n -gt 32768){throw 'PVH_COMPOSE_CONFIG_OUTPUT_LIMIT'}
     $null=$err.Append($eb,0,$n);$et=$p.StandardError.ReadAsync($eb,0,$eb.Length)
    }
   }
   Start-Sleep -Milliseconds 20
  }
  if($p.ExitCode -ne 0){return [pscustomobject]@{ExitCode=$p.ExitCode;Json=$null;StderrPresent=($err.Length -gt 0)}}
  return [pscustomobject]@{ExitCode=0;Json=$out.ToString();StderrPresent=($err.Length -gt 0)}
 }finally{
  if($started -and !$p.HasExited){$p.Kill($true);$null=$p.WaitForExit(5000)}
  $p.Dispose()
 }
}
# The diagnostic allowlist is fixed and does not change the validator's policy.
function Classify-KnownComposeExtra([string]$Name,[System.Text.Json.JsonElement]$Value,[string]$Path){
 $known=@('command','entrypoint','attach','scale','deploy','platform','container_name','hostname','labels','network_mode','profiles','driver','external','enable_ipv4','enable_ipv6','ipam','name','uid','gid','mode','driver_opts','logging','stop_grace_period','stop_signal','user','working_dir','expose','ports','configs','secrets','privileged','init','tty','stdin_open','read_only','cap_add','cap_drop','security_opt','extra_hosts','dns','dns_search','dns_opt','devices','tmpfs','group_add','shm_size','ipc','pid','uts','cgroup','cgroup_parent')
 if($Name -cnotin $known){return 'UNKNOWN_EXTRA_PROPERTY'}
 $kind=$Value.ValueKind.ToString().ToUpperInvariant()
 $class='OTHER'
 switch -CaseSensitive ($Name){
  'attach' {if($kind -ceq 'TRUE'){$class='DEFAULT_TRUE'}}
  'scale' {if($kind -ceq 'NUMBER' -and $Value.GetRawText() -ceq '1'){$class='DEFAULT_ONE'}}
  'external' {if($kind -ceq 'FALSE'){$class='DEFAULT_FALSE'}}
  'enable_ipv4' {if($kind -ceq 'TRUE'){$class='DEFAULT_TRUE'}}
  'enable_ipv6' {if($kind -ceq 'FALSE'){$class='DEFAULT_FALSE'}}
  'driver' {if($kind -ceq 'STRING' -and $Value.GetString() -cin @('bridge','default')){$class='KNOWN_DEFAULT_DRIVER'}}
  'name' {
   if($kind -ceq 'STRING' -and $Path -ceq 'CANDIDATE.secrets.pvh_tls_health_password' -and
      $Value.GetString() -ceq 'pvh_tls_structural_fixture_pvh_tls_health_password'){$class='EXACT_SYNTHETIC_SECRET_NAME'}
  }
  'mode' {if($kind -ceq 'NUMBER' -and $Value.GetRawText() -ceq '292'){$class='DEFAULT_0444'}}
  'uid' {if($kind -ceq 'STRING' -and $Value.GetString() -ceq '0'){$class='DEFAULT_ZERO'}}
  'gid' {if($kind -ceq 'STRING' -and $Value.GetString() -ceq '0'){$class='DEFAULT_ZERO'}}
 }
 if($class -ceq 'OTHER'){
  if($kind -ceq 'NULL'){$class='NULL'}
  elseif($kind -ceq 'ARRAY' -and $Value.GetArrayLength() -eq 0){$class='EMPTY_ARRAY'}
  elseif($kind -ceq 'OBJECT' -and @($Value.EnumerateObject()).Count -eq 0){$class='EMPTY_OBJECT'}
  elseif($kind -ceq 'STRING' -and $Value.GetString().Length -eq 0){$class='EMPTY_STRING'}
  elseif($kind -ceq 'FALSE'){$class='FALSE'}
 }
 return ('KNOWN_EXTRA_'+$Name.ToUpperInvariant()+':'+$kind+':'+$class)
}
function Classify-SentinelCommand([System.Text.Json.JsonElement]$Value){
 switch($Value.ValueKind){
  'Null' {return 'COMMAND_NULL'}
  'Array' {if($Value.GetArrayLength() -eq 0){return 'COMMAND_EMPTY_ARRAY'};return 'COMMAND_NONEMPTY_ARRAY'}
  'String' {if($Value.GetString().Length -eq 0){return 'COMMAND_EMPTY_STRING'};return 'COMMAND_NONEMPTY_STRING'}
  default {return 'COMMAND_OTHER_TYPE'}
 }
}
function Test-ExactSentinel([System.Text.Json.JsonElement]$Object){
 $entry=[System.Text.Json.JsonElement]::new()
 if(!$Object.TryGetProperty('entrypoint',[ref]$entry) -or $entry.ValueKind -ne [System.Text.Json.JsonValueKind]::Array -or $entry.GetArrayLength() -ne 3){return $false}
 $wanted=@('/bin/sh','-c','exit 86')
 for($i=0;$i -lt 3;$i++){if($entry[$i].ValueKind -ne [System.Text.Json.JsonValueKind]::String -or $entry[$i].GetString() -cne $wanted[$i]){return $false}}
 return $true
}

function Compare-ShapePath([System.Text.Json.JsonElement]$Expected,[System.Text.Json.JsonElement]$Actual,[string]$Path,[Collections.Generic.List[string]]$Differences){
 if($Differences.Count -ge 32){return}
 if($Expected.ValueKind -ne $Actual.ValueKind){$Differences.Add($Path+':TYPE');return}
 switch($Expected.ValueKind){
  'Object' {
   $ep=@($Expected.EnumerateObject());$ap=@($Actual.EnumerateObject())
   # Never expose unexpected property names or actual values.
   $known=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   foreach($p in $ep){$null=$known.Add($p.Name)}
   foreach($extra in $ap){
    if($Differences.Count -ge 32){return}
    if(!$known.Contains($extra.Name)){$Differences.Add($Path+':'+(Classify-KnownComposeExtra $extra.Name $extra.Value $Path))}
   }
   foreach($p in $ep){
    if($Differences.Count -ge 32){return}
    if($p.Name -cnotmatch '^[A-Za-z0-9_.-]+$'){throw 'PVH_COMPOSE_CONFIG_DIAGNOSTIC_SCOPE'}
    $other=[System.Text.Json.JsonElement]::new();$child=$Path+'.'+$p.Name
    if(!$Actual.TryGetProperty([string]$p.Name,[ref]$other)){$Differences.Add($child+':MISSING')}
    else{
     if($child -cin @('CANDIDATE.services.db-bootstrap.command','CANDIDATE.services.migrator.command') -and $other.ValueKind -ne $p.Value.ValueKind){
      $sentinel='SENTINEL_NOT_EXACT';if(Test-ExactSentinel $Actual){$sentinel='SENTINEL_EXACT'}
      $Differences.Add($child+':'+(Classify-SentinelCommand $other)+':'+$sentinel)
     }else{Compare-ShapePath $p.Value $other $child $Differences}
    }
   }
  }
  'Array' {
   $n=$Expected.GetArrayLength();$m=$Actual.GetArrayLength()
   if($n -ne $m){$Differences.Add($Path+':ARRAY_LENGTH')}
   for($i=0;$i -lt [Math]::Min($n,$m);$i++){if($Differences.Count -ge 32){return};Compare-ShapePath $Expected[$i] $Actual[$i] ($Path+'['+$i+']') $Differences}
  }
  'String' {
   $e=$Expected.GetString();$a=$Actual.GetString()
   if($e -cne $a){
    $classification='VALUE'
    if($Path -cin @('BASELINE.services.sqlserver.healthcheck.start_period','CANDIDATE.services.sqlserver.healthcheck.start_period') -and $e -ceq '90s' -and $a -cin @('1m30s','90000ms')){$classification='KNOWN_90_SECONDS_DURATION'}
    if($Path -cin @('BASELINE.services.api.build.context','BASELINE.services.migrator.build.context') -and $e -cmatch '^[A-Z]:/' -and $a.Replace([char]92,[char]47) -ceq $e){$classification='EXACT_WINDOWS_SLASH_EQUIVALENT'}
    $Differences.Add($Path+':'+$classification)
   }
  }
  'Number' {if($Expected.GetRawText() -cne $Actual.GetRawText()){$Differences.Add($Path+':VALUE')}}
 }
}
function Get-MismatchPaths([string]$expected,[string]$actual,[string]$scope){
 $a=$null;$b=$null
 try{
  $options=[System.Text.Json.JsonDocumentOptions]::new();$options.MaxDepth=24
  $a=[System.Text.Json.JsonDocument]::Parse($expected,$options)
  $b=[System.Text.Json.JsonDocument]::Parse($actual,$options)
  $diff=[Collections.Generic.List[string]]::new()
  Compare-ShapePath $a.RootElement $b.RootElement $scope $diff
  if(!$diff.Count){return ,@()}
  return ,@($diff.ToArray())
 }catch{return ,@($scope+':DIAGNOSTIC_UNAVAILABLE')}
 finally{if($a){$a.Dispose()};if($b){$b.Dispose()}}
}
$root=$null;$owned=$false;$cleanup=$false;$stage='ACQUIRE';$state='BLOCKED';$difference=@();$baseExit=$null;$candidateExit=$null;$baseStderr=$false;$candidateStderr=$false;$verified=$false
try{
 $parent=Get-Item -LiteralPath $private -Force
 if(!$parent.PSIsContainer -or $parent.FullName -cne $private -or ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'PVH_COMPOSE_CONFIG_PRIVATE_ROOT'}
 $run=[Guid]::NewGuid().ToString('N')
 $root=Join-Path $private ('PVH-ComposeStructural-'+$run)
 if(Test-Path -LiteralPath $root){throw 'PVH_COMPOSE_CONFIG_EXISTS'}
 $null=New-Item -ItemType Directory -Path $root;$owned=$true
 $project=Join-Path $root 'tests\PvhTlsComposeStructuralFixture'
 $shellRoot=Join-Path $root 'isolated-process'
 $null=New-Item -ItemType Directory -Path (Join-Path $root 'tests')
 $null=New-Item -ItemType Directory -Path $project
 $null=New-Item -ItemType Directory -Path $shellRoot
 $null=New-Item -ItemType Directory -Path (Join-Path $shellRoot 'docker-config')
 foreach($name in $pins.Keys){
  $copySource=Join-Path $fixture $name;$copyPin=$pins[$name]
  if($name -ceq 'overlay.compose.yaml.INERT'){$copySource=$revisedOverlay;$copyPin=$revisionPin}
  Copy-Item -LiteralPath $copySource -Destination (Join-Path $project $name)
  if((Get-FileHash -LiteralPath (Join-Path $project $name)).Hash -cne $copyPin){throw 'PVH_COMPOSE_CONFIG_COPY'}
 }
 foreach($name in $normalizedPins.Keys){
  Copy-Item -LiteralPath (Join-Path $revisionFolder.FullName $name) -Destination (Join-Path $project $name)
  if((Get-FileHash -LiteralPath (Join-Path $project $name)).Hash -cne $normalizedPins[$name]){throw 'PVH_COMPOSE_CONFIG_NORMALIZED_COPY'}
 }
 $projectRoot=$project.Replace([char]92,[char]47)
 $envTemplate=[IO.File]::ReadAllText((Join-Path $project 'fixture.env.INERT'))
 $envFile=Join-Path $project 'generated-synthetic.env.INERT'
 if(Test-Path -LiteralPath (Join-Path $project '.env')){throw 'PVH_COMPOSE_CONFIG_AMBIENT_ENV'}
 # The template is pinned and contains ONLY fixed synthetic values, not current process env.
 [IO.File]::WriteAllText($envFile,$envTemplate.Replace('__FIXTURE_ROOT__',$projectRoot))
 $stage='BASELINE_CONFIG';$base=Invoke-ConfigOnly $project $envFile $false $shellRoot $run;$baseExit=$base.ExitCode;$baseStderr=$base.StderrPresent
 if($baseExit -ne 0 -or [string]::IsNullOrEmpty($base.Json)){throw 'PVH_COMPOSE_CONFIG_BASELINE_EXIT'}
 $stage='CANDIDATE_CONFIG';$candidate=Invoke-ConfigOnly $project $envFile $true $shellRoot $run;$candidateExit=$candidate.ExitCode;$candidateStderr=$candidate.StderrPresent
 if($candidateExit -ne 0 -or [string]::IsNullOrEmpty($candidate.Json)){throw 'PVH_COMPOSE_CONFIG_CANDIDATE_EXIT'}
 $stage='VALIDATOR'
 $plan='[["up","--detach","--no-deps","--no-build","--pull","never","sqlserver"],["up","--detach","--no-deps","--no-build","--pull","never","api"]]'
 try{
  $r=Test-PvhTlsComposeStructure -BaselineJson $base.Json -CandidateJson $candidate.Json -TargetPlanJson $plan -FixtureRoot $projectRoot
  if(!$r.SyntheticStructureVerified -or !$r.TargetPlanVerified -or $r.LiveVerified -or $r.CanOperate -or $r.ServiceCount -ne 6){throw 'PVH_COMPOSE_CONFIG_RESULT'}
  $verified=$true;$state='SYNTHETIC_COMPOSE_CONFIG_PASSED';$stage='COMPLETE'
 }catch{
  $expectedBase=[IO.File]::ReadAllText((Join-Path $project 'normalized-baseline-v2.json')).Replace('__FIXTURE_ROOT__',$projectRoot)
  $expectedCandidate=[IO.File]::ReadAllText((Join-Path $project 'normalized-candidate-v2.json')).Replace('__FIXTURE_ROOT__',$projectRoot)
  $difference=@(foreach($item in (Get-MismatchPaths $expectedBase $base.Json 'BASELINE')){$item};foreach($item in (Get-MismatchPaths $expectedCandidate $candidate.Json 'CANDIDATE')){$item})
  if(!$difference.Count){$difference=@('VALIDATOR:REJECTED_WITHOUT_KNOWN_DIFF')}
  $stage='MODEL_MISMATCH'
 }
}catch{
 # No exception message or raw output can contain configuration, credentials or host information.
 $state='BLOCKED'
}finally{
 if(!$owned){$cleanup=$true}
 elseif($root){
  try{
   $item=Get-Item -LiteralPath $root -Force
   $expectedRoot=Join-Path $private ('PVH-ComposeStructural-'+$run)
   if($item.FullName -cne $expectedRoot -or !$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'PVH_COMPOSE_CONFIG_CLEANUP_SCOPE'}
   $all=@(Get-ChildItem -LiteralPath $expectedRoot -Force -Recurse)
   if(@($all|Where-Object {($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -or !$_.FullName.StartsWith($expectedRoot+'\',[StringComparison]::OrdinalIgnoreCase)}).Count){throw 'PVH_COMPOSE_CONFIG_CLEANUP_SCOPE'}
   Remove-Item -LiteralPath $expectedRoot -Recurse -Force
   $cleanup=!(Test-Path -LiteralPath $expectedRoot)
  }catch{$cleanup=$false}
 }
}
if(!$cleanup){$state='BLOCKED';$stage='CLEANUP';$verified=$false}
[pscustomobject]@{State=$state;Stage=$stage;BaselineExit=$baseExit;CandidateExit=$candidateExit;BaselineStderrPresent=$baseStderr;CandidateStderrPresent=$candidateStderr;Differences=@($difference|Select-Object -First 64);SyntheticStructureVerified=$verified;CleanupConfirmed=$cleanup;LiveVerified=$false;CanOperate=$false}|ConvertTo-Json -Depth 6 -Compress
if(!$verified -or !$cleanup){exit 2};exit 0
