param(
    [switch]$ExigirPronto,
    [switch]$ReceptorEmExecucao,
    [string]$BaseUrl,
    [string]$EmailAlerta
)
$ErrorActionPreference = 'Stop'
$ready = $true
$preflight = Join-Path $PSScriptRoot 'Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1'
try {
    & $preflight -ExigirPronto -ReceptorEmExecucao:$ReceptorEmExecucao
    Write-Host 'PASS: pre-requisitos locais confirmados.'
} catch {
    Write-Warning 'Pre-requisitos locais incompletos; homologacao externa bloqueada.'
    $ready = $false
}
$cloudflared = Get-Command cloudflared -ErrorAction SilentlyContinue
if (-not $cloudflared) {
    $localBinary = Join-Path $env:LOCALAPPDATA 'PVHSAUDE\tools\cloudflared.exe'
    if (Test-Path -LiteralPath $localBinary) {
        $signature = Get-AuthenticodeSignature -LiteralPath $localBinary
        if ($signature.Status -eq 'Valid' -and
            $signature.SignerCertificate.Subject -match 'O="?Cloudflare, Inc\.') {
            $cloudflared = $localBinary
        } else {
            Write-Warning 'cloudflared local sem assinatura valida da Cloudflare.'
        }
    }
}
if (-not $cloudflared) {
    Write-Warning 'cloudflared indisponivel ou nao verificado neste computador.'
    $ready = $false
} else { Write-Host 'PASS: cloudflared localizado e disponivel para janela supervisionada.' }
if ([string]::IsNullOrWhiteSpace($BaseUrl) -or $BaseUrl -cnotmatch '^https://[a-z0-9-]+[.]trycloudflare[.]com$') {
    Write-Warning 'BaseUrl HTTPS do tunel nao informada ou fora do formato permitido.'
    $ready = $false
} else { Write-Host 'PASS: formato da BaseUrl de homologacao validado; conectividade nao testada.' }
if ([string]::IsNullOrWhiteSpace($EmailAlerta) -or $EmailAlerta -notmatch '^[^\s@]+@[^\s@]+\.[^\s@]+$') {
    Write-Warning 'Email de alerta autorizado nao informado em formato valido.'
    $ready = $false
} else { Write-Host 'PASS: formato de email valido (autorizacao do destinatario deve ser confirmada).' }
if ($ready) {
    Write-Host 'PASS: requisitos preliminares presentes. Ainda e obrigatorio validar HTTPS, permissao de cadastro e janela supervisionada.'
} else {
    Write-Host 'PENDENTE: nao cadastrar nem ativar webhook. Nenhuma chamada externa efetuada.'
}
if ($ExigirPronto -and -not $ready) { throw 'Janela de homologacao nao aprovada.' }
