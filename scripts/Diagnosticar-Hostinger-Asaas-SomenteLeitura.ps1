#requires -Version 5.1
<#
.SYNOPSIS
  Preflight de implantação PVHSAUDE na Hostinger: execução apenas na VPS autorizada.
.DESCRIPTION
  Não reinicia containers, não altera arquivos, não executa migrations,
  não faz HTTP POST e não lê ou imprime variáveis de ambiente/segredos.
#>
[CmdletBinding()]
param([string]$ComposeFile = './compose.yaml', [string]$CaddyFile = './Caddyfile')
$ErrorActionPreference = 'Stop'
function Check($name, [bool]$ok) {
    Write-Host ($(if ($ok) {'PASS'} else {'PENDENTE'}) + ': ' + $name)
}
Write-Host 'PVHSAUDE - Hostinger: diagnostico local SOMENTE LEITURA'
if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'Docker indisponivel neste ambiente. Execute somente na VPS autorizada.'
}
if (-not (Test-Path -LiteralPath $ComposeFile) -or -not (Test-Path -LiteralPath $CaddyFile)) {
    throw 'compose.yaml ou Caddyfile ausente no diretorio de implantacao.'
}
$cfg = Get-Content -LiteralPath $CaddyFile -Raw
Check 'Caddyfile encaminha webhook POST para api:8080' (
    $cfg -match 'method\s+POST' -and
    $cfg -match 'path\s+/api/integracoes/asaas/webhook' -and
    $cfg -match 'reverse_proxy\s+api:8080')
Check 'Caddyfile encaminha trafego Web a web:8080' ($cfg -match 'reverse_proxy\s+web:8080')
Write-Host 'Containers e saúde (sem variaveis de ambiente):'
docker compose -f $ComposeFile ps --format 'table {{.Service}}\t{{.State}}\t{{.Health}}'
if ($LASTEXITCODE -ne 0) { throw 'Falha ao consultar docker compose ps.' }
Write-Host 'Caddy: validar arquivo efetivo e servidor configurado (sem emitir eventos):'
docker compose -f $ComposeFile exec -T caddy caddy validate --config /etc/caddy/Caddyfile
Check 'Caddyfile ativo validado' ($LASTEXITCODE -eq 0)
Write-Host 'Caddy: testar resolução DNS interna de api e web:'
docker compose -f $ComposeFile exec -T caddy sh -c 'getent hosts api web'
Check 'Caddy resolve destinos internos' ($LASTEXITCODE -eq 0)
Write-Host 'Receptor API: verificar saúde pela rede Docker interna:'
docker compose -f $ComposeFile exec -T caddy sh -c 'wget -q -O /dev/null -T 5 http://api:8080/health'
Check 'GET /health da API via rede interna' ($LASTEXITCODE -eq 0)
Write-Host 'ATENCAO: status HTTP do webhook real e historico de entregas devem ser confirmados no Asaas Sandbox.'
Write-Host 'Nenhuma cobrança, migração ou atualização de containers foi executada.'
