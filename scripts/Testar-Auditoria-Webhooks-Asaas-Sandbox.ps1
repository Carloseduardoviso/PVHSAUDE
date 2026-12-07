param()
$ErrorActionPreference = 'Stop'
$target = Join-Path $PSScriptRoot 'Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1'
$oldAppData = $env:APPDATA
$oldLocalAppData = $env:LOCALAPPDATA
$root = Join-Path ([IO.Path]::GetTempPath()) ('PVHSAUDE-Auditoria-Mock-' + [guid]::NewGuid().ToString('N'))
try {
    $env:APPDATA = Join-Path $root 'Roaming'
    $env:LOCALAPPDATA = Join-Path $root 'Local'
    $secretDir = Join-Path $env:APPDATA 'Microsoft\UserSecrets\PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418'
    [void](New-Item -ItemType Directory -Path $secretDir -Force)
    # Credencial ficticia no diretorio temporario; este teste nao usa rede.
    '{"Asaas:ApiKey":"$aact_hmlg_TESTE_LOCAL_SEM_ACESSO"}' | Set-Content -LiteralPath (Join-Path $secretDir 'secrets.json') -Encoding UTF8
    $cases = @(
        @{ Name='Lista vazia e completa'; Pages=@(@{ data=@(); hasMore=$false }); Exit=0; Marker='PASS: nenhum webhook habilitado' },
        @{ Name='Webhook inativo'; Pages=@(@{ data=@(@{ id='whk_inativo'; url='https://exemplo.invalid/webhook'; enabled=$false; interrupted=$false }); hasMore=$false }); Exit=0; Marker='PASS: nenhum webhook habilitado' },
        @{ Name='Ativo fora de ID local'; Pages=@(@{ data=@(@{ id='whk_ativo'; url='https://teste.trycloudflare.com/webhook'; enabled=$true; interrupted=$false }); hasMore=$false }); Exit=1; Marker='Encerramento NAO aprovado' },
        @{ Name='Pagina vazia incompleta'; Pages=@(@{ data=@(); hasMore=$true }); Exit=1; Marker='Pagina vazia' },
        @{ Name='Marcador ausente'; Pages=@(@{ data=@() }); Exit=1; Marker='Resposta de listagem incompleta' },
        @{ Name='Marcador invalido'; Pages=@(@{ data=@(); hasMore='false' }); Exit=1; Marker='Marcador de paginacao invalido' },
        @{ Name='Estado enabled ausente'; Pages=@(@{ data=@(@{ id='whk_sem_enabled'; url='https://exemplo.invalid/webhook'; interrupted=$false }); hasMore=$false }); Exit=1; Marker='dados de estado incompletos' },
        @{ Name='Estado interrupted ausente'; Pages=@(@{ data=@(@{ id='whk_sem_interrupted'; url='https://exemplo.invalid/webhook'; enabled=$false }); hasMore=$false }); Exit=1; Marker='dados de estado incompletos' },
        @{ Name='Duas paginas com ativo na segunda'; Pages=@(@{ data=@(@{ id='whk_um'; url='https://exemplo.invalid/webhook'; enabled=$false; interrupted=$false }); hasMore=$true }, @{ data=@(@{ id='whk_dois'; url='https://exemplo.invalid/webhook'; enabled=$true; interrupted=$false }); hasMore=$false }); Exit=1; Marker='Encerramento NAO aprovado' },
        @{ Name='Fila interrompida bloqueia encerramento'; Pages=@(@{ data=@(@{ id='whk_interrompido'; url='https://exemplo.invalid/webhook'; enabled=$false; interrupted=$true }); hasMore=$false }); Exit=1; Marker='Encerramento NAO aprovado automaticamente' },
        @{ Name='Booleano enabled em texto'; Pages=@(@{ data=@(@{ id='whk_texto'; url='https://exemplo.invalid/webhook'; enabled='false'; interrupted=$false }); hasMore=$false }); Exit=1; Marker='dados de estado incompletos' },
        @{ Name='URL ausente'; Pages=@(@{ data=@(@{ id='whk_sem_url'; enabled=$false; interrupted=$false }); hasMore=$false }); Exit=1; Marker='dados de estado incompletos' },
        @{ Name='ID ausente'; Pages=@(@{ data=@(@{ url='https://exemplo.invalid/webhook'; enabled=$false; interrupted=$false }); hasMore=$false }); Exit=1; Marker='dados de estado incompletos' },
        @{ Name='Falha de rede simulada'; Pages=@(@{ NetworkError=$true }); Exit=1; Marker='Falha de rede simulada' }
    )
    $failed = 0
    foreach ($case in $cases) {
        $global:mockPages = $case.Pages
        $global:mockCalls = 0
        function global:Invoke-RestMethod {
            param($Method, $Uri, $Headers, $TimeoutSec)
            if ($Method -ne 'Get' -or $Uri -notlike 'https://api-sandbox.asaas.com/v3/webhooks?*') { throw 'Chamada de rede inesperada bloqueada pelo mock.' }
            $n = $global:mockCalls
            $global:mockCalls++
            if ($n -ge $global:mockPages.Count) { throw 'Consulta excedeu paginas simuladas.' }
            $page = $global:mockPages[$n]
            if ($page.ContainsKey('NetworkError') -and $page.NetworkError) { throw 'Falha de rede simulada' }
            $items = @($page.data | Where-Object { $null -ne $_ } | ForEach-Object { [pscustomobject]$_ })
            $payload = @{ data=$items }
            if ($page.ContainsKey('hasMore')) { $payload.hasMore = $page.hasMore }
            return [pscustomobject]$payload
        }
        try {
            $messages = @(& $target -ExigirInativo 6>&1 3>&1 2>&1 | Out-String)
            $success = $true
        } catch {
            $messages = @($_.Exception.Message)
            $success = $false
        }
        $expectedSuccess = ($case.Exit -eq 0)
        $combined = ($messages -join ' ')
        if ($success -ne $expectedSuccess -or $combined -notlike ('*' + $case.Marker + '*')) {
            Write-Host ('FAIL: ' + $case.Name + ' | success=' + $success + ' | ' + $combined)
            $failed++
        } else {
            Write-Host ('PASS: ' + $case.Name)
        }
    }
    if ($failed -ne 0) { throw "$failed teste(s) falharam." }
    Write-Host ('PASS: ' + $cases.Count + ' cenarios simulados. Nenhuma chamada externa efetuada.')
} finally {
    Remove-Item Function:\Invoke-RestMethod -ErrorAction SilentlyContinue
    $env:APPDATA = $oldAppData
    $env:LOCALAPPDATA = $oldLocalAppData
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
