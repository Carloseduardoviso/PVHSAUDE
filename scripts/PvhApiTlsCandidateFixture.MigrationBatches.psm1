Set-StrictMode -Version Latest
function New-PvhApiMigrationBatchScript {
 [CmdletBinding()]
 param([Parameter(Mandatory)][byte[]]$Original)
 $originalPin='C87D61CFADCC3D7817ED99E47039EFE0715287C5CFA10DCE25EED0E839D5B146'
 if($Original.Length -ne 65754 -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Original)) -cne $originalPin -or $Original[0] -ne 239 -or $Original[1] -ne 187 -or $Original[2] -ne 191){throw 'ORIGINAL_SCHEMA_PIN'}
 $utf8=[Text.UTF8Encoding]::new($false,$true)
 $text=$utf8.GetString($Original,3,$Original.Length-3)
 # Keep original physical line endings and all SQL bytes. GO lines are utility
 # delimiters, not SQL statements, and retain open transactions on one connection.
 $newline=if($text.Contains("`r`n")){"`r`n"}else{"`n"}
 if(($newline -ceq "`r`n" -and $text -match '(?<!\r)\n') -or $text -match '\r(?!\n)'){throw 'SCHEMA_LINE_ENDINGS'}
 $go=[regex]::Matches($text,'(?m)^GO\r?\n')
 if($go.Count -ne 61){throw 'ORIGINAL_BATCH_COUNT'}
 $tail=$text.Substring($go[60].Index+$go[60].Length)
 if(![string]::IsNullOrWhiteSpace($tail)){throw 'ORIGINAL_TRAILING_SQL'}
 $known=@{
  '20260908195654_IdentificadoresGuid'=@{Index=3;Anchors=@('UPDATE [Beneficiario] SET [NovoId] = NEWID();','DECLARE @var4 nvarchar(max);');Before=@('ALTER TABLE [Dependente] ADD [NovoBeneficiarioId] uniqueidentifier NULL;',"EXEC sp_rename N'[Dependente].[NovoBeneficiarioId]', N'BeneficiarioId', 'COLUMN';")}
  '20260909173606_PermissoesMenusUsuarios'=@{Index=16;Anchors=@('UPDATE [Usuario] SET [MenusPermitidos]');Before=@("ALTER TABLE [Usuario] ADD [MenusPermitidos] nvarchar(500) NOT NULL DEFAULT N'';")}
  '20260918212506_BeneficiarioCodigo'=@{Index=25;Anchors=@('UPDATE [Beneficiario] SET [Codigo]');Before=@('ALTER TABLE [Beneficiario] ADD [Codigo] nvarchar(10) NULL;')}
  '20260918213332_DependenteCodigo'=@{Index=26;Anchors=@('WITH Maximo AS (SELECT ISNULL(MAX(TRY_CONVERT(int, SUBSTRING([Codigo]');Before=@('ALTER TABLE [Dependente] ADD [Codigo] nvarchar(10) NULL;')}
  '20261212171220_AdicionaSnapshotParcelasAsaas20261212'=@{Index=57;Anchors=@('UPDATE dbo.AsaasCobrancaVinculo');Before=@('ALTER TABLE [AsaasCobrancaVinculo] ADD [VersaoPoliticaParcelamento] nvarchar(80) NULL;')}
 }
 $insertions=[Collections.Generic.List[object]]::new()
 $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
 $boundaryCount=0;$start=$go[0].Index+$go[0].Length
 for($i=1;$i -le 60;$i++){
  $end=$go[$i].Index;$batch=$text.Substring($start,$end-$start)
  $ledger=[regex]::Matches($batch,"INSERT INTO \[__EFMigrationsHistory\] \(\[MigrationId\], \[ProductVersion\]\)\s*VALUES \(N'([0-9]{14}_[A-Za-z0-9_]+)', N'10\.0\.11'\);")
  if($ledger.Count -ne 1 -or [regex]::Matches($batch,'(?m)^BEGIN TRANSACTION;\s*$').Count -ne 1 -or [regex]::Matches($batch,'(?m)^COMMIT;\s*$').Count -ne 1 -or !$batch.TrimStart().StartsWith('BEGIN TRANSACTION;',[StringComparison]::Ordinal) -or !$batch.TrimEnd().EndsWith('COMMIT;',[StringComparison]::Ordinal)){throw 'ORIGINAL_MIGRATION_SHAPE'}
  $migration=$ledger[0].Groups[1].Value
  if(!$seen.Add($migration) -or $migration -ceq '20261226233733_AsaasProductionPersistenciaSegregada'){throw 'ORIGINAL_MIGRATION_IDS'}
  $number=$i.ToString('000',[Globalization.CultureInfo]::InvariantCulture)
  $begin="IF @@TRANCOUNT<>0 THROW 51000,'Fixture transaction begin',1;"+$newline+"SELECT 'PVH_API_MIGRATION_${number}_BEGIN';"+$newline+'GO'+$newline
  $after="IF @@TRANCOUNT<>0 OR NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migration' AND ProductVersion=N'10.0.11') THROW 51000,'Fixture transaction end',1;"+$newline+"SELECT 'PVH_API_MIGRATION_${number}_END';"+$newline+'GO'+$newline
  $insertions.Add([pscustomobject]@{Offset=$start;Order=1;Text=$begin;Kind='BEGIN'})
  $insertions.Add([pscustomobject]@{Offset=$end+$go[$i].Length;Order=0;Text=$after;Kind='END'})
  if($known.ContainsKey($migration)){
   $spec=$known[$migration];if($spec.Index -ne $i){throw 'KNOWN_INDEX_CHANGED'}
   for($j=0;$j -lt $spec.Anchors.Count;$j++){
    $anchor=[regex]::Matches($batch,'(?m)^'+[regex]::Escape($spec.Anchors[$j]))
    $before=[regex]::Matches($batch,'(?m)^'+[regex]::Escape($spec.Before[$j]))
    if($anchor.Count -ne 1 -or $before.Count -ne 1 -or $before[0].Index -ge $anchor[0].Index){throw 'KNOWN_BOUNDARY_CHANGED'}
    $insertions.Add([pscustomobject]@{Offset=$start+$anchor[0].Index;Order=2;Text='GO'+$newline;Kind='BOUNDARY'})
    $boundaryCount++
   }
  }
  $start=$end+$go[$i].Length
 }
 if($seen.Count -ne 60 -or $boundaryCount -ne 6 -or $insertions.Count -ne 126 -or !$seen.Contains('20260908174441_CreateBeneficiarios') -or !$seen.Contains('20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas')){throw 'ORIGINAL_MIGRATION_COUNT'}
 $builder=[Text.StringBuilder]::new();$cursor=0;$positions=[Collections.Generic.List[object]]::new()
 foreach($item in @($insertions|Sort-Object Offset,Order)){
  if($item.Offset -lt $cursor -or $item.Offset -gt $text.Length){throw 'INSERTION_SCOPE'}
  if($item.Offset -gt $cursor){[void]$builder.Append($text.Substring($cursor,$item.Offset-$cursor))}
  $positions.Add([pscustomobject]@{Offset=$builder.Length;Length=$item.Text.Length;Text=$item.Text})
  [void]$builder.Append($item.Text);$cursor=$item.Offset
 }
 [void]$builder.Append($text.Substring($cursor))
 $derived=$builder.ToString()
 if([regex]::Matches($derived,'(?m)^GO\r?\n').Count -ne 187 -or [regex]::Matches($derived,"SELECT 'PVH_API_MIGRATION_[0-9]{3}_(?:BEGIN|END)';").Count -ne 120){throw 'DERIVED_BATCH_COUNT'}
 # Reverse exactly the insertion spans; no normalization or reformatting.
 for($i=$positions.Count-1;$i -ge 0;$i--){
  $item=$positions[$i]
  if($builder.ToString($item.Offset,$item.Length) -cne $item.Text){throw 'REVERSE_INSERTION_MISMATCH'}
  [void]$builder.Remove($item.Offset,$item.Length)
 }
 $reconstructed=[byte[]](@(239,187,191)+$utf8.GetBytes($builder.ToString()))
 if([Convert]::ToBase64String($reconstructed) -cne [Convert]::ToBase64String($Original)){throw 'ORIGINAL_RECONSTRUCTION_MISMATCH'}
 $derivedBytes=[byte[]](@(239,187,191)+$utf8.GetBytes($derived))
 return [pscustomobject]@{OriginalSha256=$originalPin;DerivedSha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($derivedBytes));MigrationCount=60;BoundaryCount=6;MarkerCount=120;OriginalReconstructionVerified=$true;Bytes=$derivedBytes}
}
function Get-PvhApiMigrationProgress {
 [CmdletBinding()]
 param([Parameter(Mandatory)][AllowEmptyString()][string]$Text)
 $invalid=[pscustomobject]@{Valid=$false;LastCompleted=0;ActiveIndex=$null;Complete=$false}
 if($Text.Length -gt 65536){return $invalid}
 $last=0;$active=$null
 foreach($line in @($Text -split '\r?\n')){
  $x=$line.Trim()
  if($x -notmatch 'PVH_API_MIGRATION_'){continue}
  if($x -cnotmatch '^PVH_API_MIGRATION_([0-9]{3})_(BEGIN|END)$'){return $invalid}
  $number=[int]$Matches[1];$event=$Matches[2]
  if($number -lt 1 -or $number -gt 60){return $invalid}
  if($event -ceq 'BEGIN'){
   if($null -ne $active -or $number -ne $last+1){return $invalid}
   $active=$number
  }else{
   if($null -eq $active -or $number -ne $active){return $invalid}
   $last=$number;$active=$null
  }
 }
 return [pscustomobject]@{Valid=$true;LastCompleted=$last;ActiveIndex=$active;Complete=($last -eq 60 -and $null -eq $active)}
}
Export-ModuleMember -Function New-PvhApiMigrationBatchScript,Get-PvhApiMigrationProgress
