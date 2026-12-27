Set-StrictMode -Version Latest
function New-PvhFixturePlan {
    param([Parameter(Mandatory)][guid]$Run,[Parameter(Mandatory)][guid]$Source,[Parameter(Mandatory)][guid]$Destination)
    if($Run -eq [guid]::Empty -or $Source -eq [guid]::Empty -or $Destination -eq [guid]::Empty -or
       $Run -eq $Source -or $Run -eq $Destination -or $Source -eq $Destination){throw 'Invalid fixture identities'}
    $r=$Run.ToString('N');$s=$Source.ToString('N');$d=$Destination.ToString('N')
    [pscustomobject]@{
        Run=$r; SourceId=$s; DestinationId=$d; Endpoint="$r.fixture.invalid"; WrongEndpoint="wrong-$r.fixture.invalid"
        MachineHost=("pvh"+$r.Substring(0,12)); ClientHost=("pvc"+$r.Substring(0,12))
        Network="pvh-fixture-net-$r"; Volume="pvh-fixture-data-$r"; Server="pvh-fixture-sql-$r"; Client="pvh-fixture-client-$r"
        Source="PVHBackupSrc_$s"; Destination="PVHBackupDst_$d"; Backup="/var/opt/mssql/backup/pvh-fixture-$r.bak"
        SourceData="/var/opt/mssql/data/pvh-src-$s.mdf"; SourceLog="/var/opt/mssql/data/pvh-src-$s.ldf"
        DestinationData="/var/opt/mssql/data/pvh-dst-$d.mdf"; DestinationLog="/var/opt/mssql/data/pvh-dst-$d.ldf"
    }
}
function Convert-PvhFixtureIpv4([string]$Value){
    if($Value -cnotmatch '^(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})$'){throw 'ENDPOINT_IPV4'}
    $octets=@($Value.Split('.')|ForEach-Object{[int]$_})
    if(@($octets|Where-Object{$_ -gt 255}).Count){throw 'ENDPOINT_IPV4'}
    return ([long]$octets[0]*16777216+[long]$octets[1]*65536+[long]$octets[2]*256+[long]$octets[3])
}
function Assert-PvhFixtureEmptyIpam([string]$Json){
    if($Json.Length -lt 1 -or $Json.Length -gt 512){throw 'ENDPOINT_IPV6_IPAM'}
    $doc=$null
    try{
        $doc=[System.Text.Json.JsonDocument]::Parse($Json)
        if($doc.RootElement.ValueKind -eq [System.Text.Json.JsonValueKind]::Null){return}
        if($doc.RootElement.ValueKind -ne [System.Text.Json.JsonValueKind]::Object){throw 'ENDPOINT_IPV6_IPAM'}
        $seen=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach($entry in $doc.RootElement.EnumerateObject()){
            if(!$seen.Add($entry.Name) -or $entry.Name -cnotin @('IPv4Address','IPv6Address','LinkLocalIPs')){throw 'ENDPOINT_IPV6_IPAM'}
            if($entry.Value.ValueKind -eq [System.Text.Json.JsonValueKind]::Null){continue}
            if($entry.Name -ceq 'LinkLocalIPs'){
                if($entry.Value.ValueKind -ne [System.Text.Json.JsonValueKind]::Array -or $entry.Value.GetArrayLength() -ne 0){throw 'ENDPOINT_IPV6_IPAM'}
            }elseif($entry.Value.ValueKind -ne [System.Text.Json.JsonValueKind]::String -or $entry.Value.GetString() -cne ''){throw 'ENDPOINT_IPV6_IPAM'}
        }
    }catch{throw 'ENDPOINT_IPV6_IPAM'}finally{if($null -ne $doc){$doc.Dispose()}}
}
function New-PvhFixtureEndpointBinding{
    param($Plan,[string]$PlanSha256,[string]$NetworkId,[string]$SqlId,[string]$ClientId,[string]$SqlHost,[string]$ClientHost,
    [string]$Subnet,[string]$Gateway,[string]$SqlIp,[string]$ClientIp,[int]$SqlPrefix,[int]$ClientPrefix,
    [string]$NetworkSqlCidr,[string]$NetworkClientCidr,[string]$SqlEndpointId,[string]$ClientEndpointId,[string]$NetworkSqlEndpointId,[string]$NetworkClientEndpointId,
    [string]$SqlNetworkId,[string]$ClientNetworkId,[string]$SqlGateway,[string]$ClientGateway,[string[]]$SqlAliases,[string[]]$ClientAliases,
    [string]$NetworkEnableIPv6,[string]$SqlGlobalIPv6,[string]$ClientGlobalIPv6,[string]$SqlMemberIPv6,[string]$ClientMemberIPv6,
    [string]$SqlGlobalIPv6Prefix,[string]$ClientGlobalIPv6Prefix,[string]$SqlIPv6Gateway,[string]$ClientIPv6Gateway,[string]$SqlIpamJson,[string]$ClientIpamJson)
    # Docker 29 netip values have different String() vs MarshalText() zero representations.
    # Require only official JSON empty strings/number zero, never human "invalid IP/Prefix".
    $groups=@(
        @{Fields=@('NetworkEnableIPv6');Value='false';Code='ENDPOINT_IPV6_NETWORK'},
        @{Fields=@('SqlMemberIPv6','ClientMemberIPv6');Value='""';Code='ENDPOINT_IPV6_MEMBER'},
        @{Fields=@('SqlGlobalIPv6','ClientGlobalIPv6');Value='""';Code='ENDPOINT_IPV6_GLOBAL'},
        @{Fields=@('SqlGlobalIPv6Prefix','ClientGlobalIPv6Prefix');Value='0';Code='ENDPOINT_IPV6_PREFIX'},
        @{Fields=@('SqlIPv6Gateway','ClientIPv6Gateway');Value='""';Code='ENDPOINT_IPV6_GATEWAY'}
    )
    foreach($group in $groups){
        foreach($field in $group.Fields){
            if(!$PSBoundParameters.ContainsKey($field) -or $null -eq $PSBoundParameters[$field] -or $PSBoundParameters[$field] -cne $group.Value){throw $group.Code}
        }
    }
    if(!$PSBoundParameters.ContainsKey('SqlIpamJson') -or !$PSBoundParameters.ContainsKey('ClientIpamJson')){throw 'ENDPOINT_IPV6_IPAM'}
    Assert-PvhFixtureEmptyIpam $SqlIpamJson;Assert-PvhFixtureEmptyIpam $ClientIpamJson
    if($PlanSha256 -cnotmatch '^[A-F0-9]{64}$' -or $PlanSha256 -ceq ('0'*64)){throw 'ENDPOINT_PLAN_HASH'}
    $ids=@($NetworkId,$SqlId,$ClientId,$SqlEndpointId,$ClientEndpointId)
    if(@($ids|Where-Object{$_ -cnotmatch '^[a-f0-9]{64}$' -or $_ -ceq ('0'*64)}).Count -or @($ids|Sort-Object -Unique).Count -ne 5){throw 'ENDPOINT_IDS'}
    if($SqlNetworkId -cne $NetworkId -or $ClientNetworkId -cne $NetworkId -or $NetworkSqlEndpointId -cne $SqlEndpointId -or $NetworkClientEndpointId -cne $ClientEndpointId){throw 'ENDPOINT_ID_MISMATCH'}
    if($Plan.Run -cnotmatch '^[a-f0-9]{32}$' -or $SqlHost -cne ('pvh'+$Plan.Run.Substring(0,12)) -or $ClientHost -cne ('pvc'+$Plan.Run.Substring(0,12)) -or $SqlHost -cne $Plan.MachineHost -or $ClientHost -cne $Plan.ClientHost -or $Plan.Endpoint -cne "$($Plan.Run).fixture.invalid" -or $Plan.WrongEndpoint -cne "wrong-$($Plan.Run).fixture.invalid"){throw 'ENDPOINT_HOST'}
    # Docker 29.10.2 standalone endpoint Aliases contains user-specified aliases only.
    # Name/hostname/short ID belong to DNSNames, never a fallback for missing Aliases.
    if($null -eq $SqlAliases -or $SqlAliases.Count -ne 2){throw 'ENDPOINT_ALIAS_SQL'}
    foreach($alias in @($Plan.Endpoint,$Plan.WrongEndpoint)){
        if(@($SqlAliases|Where-Object{$_ -ceq $alias}).Count -ne 1){throw 'ENDPOINT_ALIAS_SQL'}
    }
    if($null -eq $ClientAliases -or $ClientAliases.Count -ne 1 -or $ClientAliases[0] -cne $Plan.ClientHost){throw 'ENDPOINT_ALIAS_CLIENT'}
    if($Subnet -cnotmatch '^([^/]+)/([1-9][0-9]?)$'){throw 'ENDPOINT_SUBNET'}
    $networkText=$Matches[1];$prefix=[int]$Matches[2]
    if($prefix -lt 8 -or $prefix -gt 30){throw 'ENDPOINT_NETWORK_PREFIX'}
    if($SqlPrefix -ne $prefix){throw 'ENDPOINT_CONTAINER_PREFIX_SQL'}
    if($ClientPrefix -ne $prefix){throw 'ENDPOINT_CONTAINER_PREFIX_CLIENT'}
    if($NetworkSqlCidr -cne "$SqlIp/$prefix"){throw 'ENDPOINT_MEMBER_CIDR_SQL'}
    if($NetworkClientCidr -cne "$ClientIp/$prefix"){throw 'ENDPOINT_MEMBER_CIDR_CLIENT'}
    # Moby 29.10.2 internal bridge: IPAM gateway is allocated but Join sets no
    # container default gateway. Require JSON empty, not a nonempty gateway.
    if(!$PSBoundParameters.ContainsKey('SqlGateway') -or $SqlGateway -cne '""'){throw 'ENDPOINT_DEFAULT_GATEWAY_SQL'}
    if(!$PSBoundParameters.ContainsKey('ClientGateway') -or $ClientGateway -cne '""'){throw 'ENDPOINT_DEFAULT_GATEWAY_CLIENT'}
    $network=Convert-PvhFixtureIpv4 $networkText;$gatewayNumber=Convert-PvhFixtureIpv4 $Gateway;$sql=Convert-PvhFixtureIpv4 $SqlIp;$client=Convert-PvhFixtureIpv4 $ClientIp
    $size=[long][math]::Pow(2,32-$prefix);$broadcast=$network+$size-1
    if($network%$size -ne 0 -or !(($network -ge 167772160 -and $broadcast -le 184549375) -or ($network -ge 2886729728 -and $broadcast -le 2887778303) -or ($network -ge 3232235520 -and $broadcast -le 3232301055))){throw 'ENDPOINT_PRIVATE_NETWORK'}
    if(@(@($gatewayNumber,$sql,$client)|Where-Object{$_ -le $network -or $_ -ge $broadcast}).Count -or $gatewayNumber -eq $sql -or $gatewayNumber -eq $client -or $sql -eq $client){throw 'ENDPOINT_MEMBERS'}
    $canonical=@('PVH-FIXTURE-ENDPOINT-BINDING-V4','IPV6_DOCKER_METADATA_ABSENT','EXPLICIT_ALIASES_ONLY','INTERNAL_NO_DEFAULT_GATEWAY',$PlanSha256,$Plan.Run,$SqlHost,$ClientHost,$Plan.Server,$Plan.Client,$Plan.Endpoint,$Plan.WrongEndpoint,$NetworkId,$SqlId,$ClientId,$SqlEndpointId,$ClientEndpointId,$Subnet,$Gateway,$SqlIp,$ClientIp,$prefix.ToString([Globalization.CultureInfo]::InvariantCulture)) -join '|'
    [pscustomobject]@{SqlIp=$SqlIp;ClientIp=$ClientIp;Prefix=$prefix;BindingSha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))}
}
function Test-PvhFixtureImageId([string]$Value){
    return $Value -cmatch '^sha256:[a-f0-9]{64}$' -and $Value -cne ('sha256:'+('0'*64))
}
function Test-PvhFixtureEngineEndpoint([string]$Context,[string]$Endpoint,[string]$DockerHost,[string]$DockerContext){
    return $Context -ceq 'desktop-linux' -and $Endpoint -ceq 'npipe:////./pipe/dockerDesktopLinuxEngine' -and
        [string]::IsNullOrEmpty($DockerHost) -and [string]::IsNullOrEmpty($DockerContext)
}
function Get-PvhFixtureTlsObservation([int]$ExitCode,[string]$Text){
    # Exact wording documented for Linux ODBC. None of the raw native text leaves this function.
    $official='(?i)SSL routines::certificate verify failed:\s*subject name does not match host name(?=$|[\s\]\).,;:])'
    $legacy='(?i)hostname mismatch|certificate name mismatch|target principal name is incorrect'
    $ca='(?i)self-signed certificate|unable to get local issuer certificate|certificate chain was issued by an authority that is not trusted|unknown ca'
    $auth='(?i)login failed|authentication failed|permission denied|invalid object|syntax error'
    $timeout='(?i)Login timeout expired|TCP Provider: Error code 0x274D|Connection refused|server was not found or was not accessible'
    $generic='(?i)certificate verify failed'
    $hasOfficial=($Text -match $official)
    $hasLegacy=($Text -match $legacy)
    $hasCa=($Text -match $ca)
    $hasAuth=($Text -match $auth)
    $hasTimeout=($Text -match $timeout)
    $hasMarker=($Text -cmatch '(?<![A-Za-z0-9_])PVH_FIXTURE_TLS_OK(?![A-Za-z0-9_])')
    $exactMarker=($Text.Trim() -ceq 'PVH_FIXTURE_TLS_OK')
    $hasGeneric=($Text -match $generic);$multipleGeneric=([regex]::Matches($Text,$generic).Count -gt 1)
    $unclassifiedCertificateLine=$false
    foreach($line in @($Text -split '\r?\n')){
        if($line -match $generic -and $line -notmatch $official -and $line -notmatch $legacy -and $line -notmatch $ca){$unclassifiedCertificateLine=$true;break}
    }
    $hasName=$hasOfficial -or $hasLegacy
    $category='OTHER_FAILURE'
    if($ExitCode -eq 0){
        if($exactMarker){$category='ACCEPTED'}
    }elseif(!$hasAuth -and !$hasMarker -and !$unclassifiedCertificateLine -and !$multipleGeneric){
        if($hasName -and !$hasCa -and !$hasTimeout){$category='CERTIFICATE_REJECTED_NAME'}
        elseif($hasCa -and !$hasName -and !$hasTimeout){$category='CERTIFICATE_REJECTED_CA'}
        elseif(!$hasName -and !$hasCa -and !$hasGeneric -and $hasTimeout){$category='STARTUP_ONLY'}
    }
    [pscustomobject]@{Category=$category;HasOfficialName=$hasOfficial;HasLegacyName=$hasLegacy;HasCa=$hasCa;HasAuth=$hasAuth;HasTimeout=$hasTimeout;HasPositiveMarker=$hasMarker;HasExactMarker=$exactMarker;HasGenericCertificate=$hasGeneric;HasUnclassifiedCertificateLine=$unclassifiedCertificateLine}
}
function Get-PvhFixtureTlsResult([int]$ExitCode,[string]$Text){
    return (Get-PvhFixtureTlsObservation $ExitCode $Text).Category
}
function Get-PvhFixtureTlsDiagnostic([string]$Phase,[int]$ExitCode,[string]$Text){
    if($Phase -cnotin @('TLS_UNKNOWN_CA','TLS_WRONG_SAN','TLS_TRUSTED')){throw 'TLS diagnostic phase invalid'}
    $o=Get-PvhFixtureTlsObservation $ExitCode $Text
    [pscustomobject]@{Phase=$Phase;ExitCode=$ExitCode;Category=$o.Category;HasOfficialName=$o.HasOfficialName;HasLegacyName=$o.HasLegacyName;HasCa=$o.HasCa;HasAuth=$o.HasAuth;HasTimeout=$o.HasTimeout;HasPositiveMarker=$o.HasPositiveMarker;HasExactMarker=$o.HasExactMarker;HasGenericCertificate=$o.HasGenericCertificate;HasUnclassifiedCertificateLine=$o.HasUnclassifiedCertificateLine}
}
function Read-PvhFixtureTable([string[]]$Lines){
    $rows=@($Lines|Where-Object {![string]::IsNullOrWhiteSpace($_)})
    if($rows.Count -lt 3 -or $rows.Count -gt 5){throw 'Unexpected result cardinality'}
    $columns=@($rows[0].Split('|')|ForEach-Object{$_.Trim()})
    if($columns.Count -lt 2 -or $columns.Count -gt 128 -or @($columns|Sort-Object -Unique).Count -ne $columns.Count){throw 'Unexpected result columns'}
    $separators=$rows[1].Split('|')
    if($separators.Count -ne $columns.Count -or @($separators|Where-Object{$_.Trim() -notmatch '^-+$'}).Count){throw 'Unexpected result separator'}
    for($i=2;$i -lt $rows.Count;$i++){
        $cells=@($rows[$i].Split('|')|ForEach-Object{$_.Trim()})
        if($cells.Count -ne $columns.Count){throw 'Unexpected row shape'}
        $row=[ordered]@{}; for($j=0;$j -lt $columns.Count;$j++){$row[$columns[$j]]=$cells[$j]}
        [pscustomobject]$row
    }
}
function Read-PvhFixtureHeader([string[]]$Lines,$Plan){
    $rows=@(Read-PvhFixtureTable $Lines)
    if($rows.Count -ne 1){throw 'Unexpected backup header cardinality'}
    $h=$rows[0]
    if($h.DatabaseName -cne $Plan.Source -or $h.BackupType -cne '1' -or $h.Position -cne '1' -or
       $h.HasBackupChecksums -cne '1' -or $h.IsCopyOnly -cne '1'){throw 'Backup header identity mismatch'}
    $id=[guid]::Empty;$fam=[guid]::Empty
    if(![guid]::TryParseExact($h.BackupSetGUID,'D',[ref]$id) -or $id -eq [guid]::Empty -or
       ![guid]::TryParseExact($h.FamilyGUID,'D',[ref]$fam) -or $fam -eq [guid]::Empty){throw 'Backup header GUID mismatch'}
    [pscustomobject]@{BackupSetGuid=$id.ToString('D');FamilyGuid=$fam.ToString('D')}
}
function Read-PvhFixtureFileList([string[]]$Lines,$Plan){
    $rows=@(Read-PvhFixtureTable $Lines)
    if($rows.Count -ne 2){throw 'Unexpected logical file cardinality'}
    $d=@($rows|Where-Object{$_.LogicalName -ceq 'pvh_fixture_data' -and $_.PhysicalName -ceq $Plan.SourceData -and $_.Type -ceq 'D' -and $_.IsPresent -ceq '1'})
    $l=@($rows|Where-Object{$_.LogicalName -ceq 'pvh_fixture_log' -and $_.PhysicalName -ceq $Plan.SourceLog -and $_.Type -ceq 'L' -and $_.IsPresent -ceq '1'})
    if($d.Count -ne 1 -or $l.Count -ne 1){throw 'Backup filelist mismatch'}
    return $true
}
function Read-PvhFixtureArtifact([string[]]$Lines){
    $nonempty=@($Lines|Where-Object{![string]::IsNullOrWhiteSpace($_)})
    if($nonempty.Count -ne 1 -or $nonempty[0] -cnotmatch '^PVH_ARTIFACT\|([a-f0-9]{64})\|([1-9][0-9]{0,10})$' -or $Matches[1] -ceq ('0'*64)){throw 'Invalid artifact observation'}
    $hash=$Matches[1];$bytes=[long]$Matches[2]
    if($bytes -gt 17179869184){throw 'Artifact exceeds fixture limit'}
    [pscustomobject]@{Hash=$hash.ToUpperInvariant();Bytes=$bytes}
}
function Get-PvhFixtureIdleDelta([hashtable]$Before,[hashtable]$After,[int]$Ordinal,[string]$Checkpoint){
    # Identity/start used only in memory; fixed counts only leave this function.
    $points=@('ACQUIRE_NETWORK','ACQUIRE_VOLUME','ACQUIRE_SQL','ACQUIRE_CLIENT','ACQUIRE_COPY','ACQUIRE_START_SQL','ACQUIRE_START_CLIENT','ACQUIRE_EFFECTS')
    if($Ordinal -lt 1 -or $Ordinal -gt 100000 -or $Checkpoint -cnotin $points -or $Before.Count -gt 4096 -or $After.Count -gt 4096){throw 'Idle diagnostic scope invalid'}
    $categories=@('NODEMODE','VBCS')
    foreach($map in @($Before,$After)){
        foreach($entry in $map.Values){if($entry.Category -cnotin $categories){throw 'Idle diagnostic category invalid'}}
    }
    $result=[ordered]@{GuardOrdinal=$Ordinal;Checkpoint=$Checkpoint}
    foreach($category in $categories){
        $beforeCount=0;$afterCount=0;$added=0;$removed=0
        foreach($key in $Before.Keys){
            if($Before[$key].Category -cne $category){continue}
            $beforeCount++
            if(!$After.ContainsKey($key) -or $Before[$key].Start -ne $After[$key].Start -or $After[$key].Category -cne $category){$removed++}
        }
        foreach($key in $After.Keys){
            if($After[$key].Category -cne $category){continue}
            $afterCount++
            if(!$Before.ContainsKey($key) -or $After[$key].Start -ne $Before[$key].Start -or $Before[$key].Category -cne $category){$added++}
        }
        $result[$category]=[pscustomobject]@{Before=$beforeCount;After=$afterCount;Added=$added;Removed=$removed}
    }
    return [pscustomobject]$result
}
function Get-PvhFixtureIdentityDiagnostic([int]$ExitCode,[string]$Text){
    # Only fixed markers leave this function; no output, identities or server name.
    $exact=($Text.Trim() -ceq 'PVH_FIXTURE_IDENTITY_OK')
    $hasSuccess=($Text -cmatch '(?<![A-Za-z0-9_])PVH_FIXTURE_IDENTITY_OK(?![A-Za-z0-9_])')
    $hasTlsMarker=($Text -cmatch '(?<![A-Za-z0-9_])PVH_FIXTURE_TLS_OK(?![A-Za-z0-9_])')
    $auth=($Text -match '(?i)login failed|authentication failed|permission denied')
    $timeout=($Text -match '(?i)Login timeout expired|TCP Provider: Error code 0x274D|Connection refused|server was not found or was not accessible')
    $numbers=@([regex]::Matches($Text,'(?im)^\s*Msg\s+([0-9]+)\s*,')|ForEach-Object{$_.Groups[1].Value})
    $lines=@($Text -split '\r?\n'|ForEach-Object{$_.Trim()})
    $keys=@('DB','VERSION','MACHINE','TRANSPORT','AUTH_SCHEME','SERVER_IP','CLIENT_IP','PORT','ENCRYPTION')
    $categories=@('DB_MISMATCH','VERSION_MISMATCH','MACHINE_MISMATCH','TRANSPORT_MISMATCH','AUTH_SCHEME_MISMATCH','SERVER_IP_MISMATCH','CLIENT_IP_MISMATCH','PORT_MISMATCH','ENCRYPTION_MISMATCH')
    $fields=@('HasDbMismatch','HasVersionMismatch','HasMachineMismatch','HasTransportMismatch','HasAuthSchemeMismatch','HasServerIpMismatch','HasClientIpMismatch','HasPortMismatch','HasEncryptionMismatch')
    $counts=@(foreach($key in $keys){@($lines|Where-Object{$_ -ceq ('PVH_FIXTURE_IDENTITY_'+$key)}).Count})
    $markerTotal=($counts|Measure-Object -Sum).Sum
    $other=($numbers.Count -gt 1 -or @($numbers|Where-Object{$_ -cnotmatch '^5100[1-9]$'}).Count -gt 0 -or ($Text -match '(?i)syntax error|invalid object|certificate verify failed|SSL Provider'))
    $category='OTHER_FAILURE'
    if($ExitCode -eq 0 -and $exact){$category='ACCEPTED'}
    $result=[ordered]@{Phase='TLS_IDENTITY';ExitCode=$ExitCode;Category=$category;HasExactMarker=$exact}
    for($i=0;$i -lt $keys.Count;$i++){
        $observed=($numbers.Count -eq 1 -and $numbers[0] -ceq (51001+$i).ToString([Globalization.CultureInfo]::InvariantCulture) -and $counts[$i] -eq 1 -and $markerTotal -eq 1)
        $result[$fields[$i]]=$observed
        if($observed -and $ExitCode -ne 0 -and !$hasSuccess -and !$hasTlsMarker -and !$auth -and !$timeout -and !$other){$result.Category=$categories[$i]}
    }
    $result.HasAuth=$auth;$result.HasTimeout=$timeout;$result.HasOtherSqlError=$other
    [pscustomobject]$result
}
function Test-PvhFixturePositiveMarker([int]$ExitCode,[string]$Stdout,[string]$Stderr,[string]$Marker){
    if($Marker -cnotin @('PVH_FIXTURE_TLS_OK','PVH_FIXTURE_IDENTITY_OK')){return $false}
    return $ExitCode -eq 0 -and $Stdout.Trim() -ceq $Marker -and [string]::IsNullOrWhiteSpace($Stderr)
}
Export-ModuleMember -Function New-PvhFixtureEndpointBinding,New-PvhFixturePlan,Test-PvhFixtureImageId,Test-PvhFixtureEngineEndpoint,Get-PvhFixtureTlsResult,Read-PvhFixtureHeader,Read-PvhFixtureFileList,Read-PvhFixtureArtifact,Get-PvhFixtureIdleDelta,Get-PvhFixtureTlsDiagnostic,Get-PvhFixtureIdentityDiagnostic,Test-PvhFixturePositiveMarker
