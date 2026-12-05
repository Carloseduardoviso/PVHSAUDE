$ErrorActionPreference='Stop'
$root='C:\Users\Carlos Eduardo\source\repos\PVHSAUDE'
$s=Get-Content (Join-Path $root 'scripts\Testar-AmbienteFinanceiro.ps1') -Raw
$s=$s.Replace('$root=Split-Path $PSScriptRoot -Parent','$root=''C:\Users\Carlos Eduardo\source\repos\PVHSAUDE''')
$i=$s.IndexOf(' foreach($path in')
$j=$s.IndexOf('} finally {',$i)
if($i -lt 0 -or $j -lt 0){throw 'Script structure not found'}
$body=@'
 Write-Output 'Auditoria CDP anonima'
 & node "$root\scripts\Auditar-Responsividade-Administracao.cjs"
 if($LASTEXITCODE -ne 0){throw 'Auditoria visual falhou'}
 Write-Output "Evidencias: $logs"
'@
& ([scriptblock]::Create($s.Substring(0,$i)+$body+"`r`n"+$s.Substring($j)))
