# Funcoes puras para a verificacao da identidade externa Asaas.
# Nao executam rede e nunca retornam IDs nos diagnósticos.
function Test-AsaasIdentidadeRemota {
    [CmdletBinding()]
    param([object]$Resposta, [string]$Esperado)
    if ($null -eq $Resposta) { return $false }
    $propriedade = $Resposta.PSObject.Properties['id']
    if ($null -eq $propriedade -or $propriedade.Value -isnot [string] -or
        [string]::IsNullOrWhiteSpace($propriedade.Value)) { return $false }
    if ([string]::IsNullOrWhiteSpace($Esperado)) { return $false }
    if ($Esperado.Length -gt 150 -or $Esperado -notmatch '^[a-zA-Z0-9_-]+$') { return $false }
    return [string]::Equals([string]$propriedade.Value, $Esperado,
        [StringComparison]::Ordinal)
}
