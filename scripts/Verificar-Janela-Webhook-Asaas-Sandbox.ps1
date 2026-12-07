param(
    [switch]$ExigirPronto,
    [string]$BaseUrl,
    [string]$EmailAlerta
)
$ErrorActionPreference = 'Stop'
$ready = $true
$preflight = Join-Path $PSScriptRoot 'Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1'
try {
    & $preflight -ExigirPronto
    Write-Host 'PASS: pre-requisitos locais confirmados.'
} catch {
    Write-Warning 'Pre-requisitos locais incompletos; homologacao externa bloqueada.'
    $ready = $false
}
if (-not (Get-Command cloudflared -ErrorAction SilentlyContinue)) {
    Write-Warning 'cloudflared indisponivel neste computador.'
    $ready = $false
} else { Write-Host 'PASS: cloudflared localizado.' }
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
