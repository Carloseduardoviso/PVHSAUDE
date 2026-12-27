# PVH — planejador puro de configuração TLS do SQL Server (27/12/2026)

Resultado técnico local: **PURE_MSSQL_TLS_CONFIG_PASSED 102**. Mantém **NO-GO operacional**. Este artefato não valida a configuração efetiva da VPS, não executa Compose, não aplica alteração de servidor, SQL, CA, permissões, backup ou Asaas.

## Escopo

Base PVH local 0ae32d9c9d4d526d937131653422df20449aeaa7, worktree isolada. O módulo scripts/PvhMssqlTlsConfigMerge.psm1 recebe somente bytes e uma indicação booleana de presença do original; não aceita caminho de arquivo ou quatro valores arbitrários, não executa comandos externos e não persiste a entrada. Produz um candidato exclusivamente em memória e recibo de metadados, com presença/comprimentos/hash SHA256, versão, chaves alteradas e adicionadas ordenadas. O recibo não contém bytes originais, valores, caminhos oriundos da configuração ou dados privados e **não é uma autorização assinada**.

Apenas quatro valores fixos do [network] são permitidos, conforme o rascunho inerte anteriormente revisado:

- forceencryption = 1
- tlscert = /var/opt/mssql/pvh-server.crt
- tlskey = /var/opt/mssql/pvh-server.key
- tlsprotocols = 1.2

O planejador mantém bytes não relacionados, BOM UTF-8 quando existente, encoding e fim de linha uniforme LF/CRLF, espaços, comentários e ordem das linhas. Adiciona chaves ausentes na seção exata [network], ou adiciona a seção se não existir. Rejeita encoding inválido, misturas de finais de linha, controles, limite de tamanho, seções inválidas/duplicadas/aliases, DEFAULT, chaves duplicadas e aliases, linhas continuadas e valores TLS ambíguos, inclusive comentários inline, aspas e caminhos não suportados. A gramática é deliberadamente conservadora: um arquivo legítimo que não pertença a essa gramática deve ser revisado separadamente, sem flexibilização automática.

- `New-PvhMssqlTlsConfigPlan` calcula candidato/recibo sem efeitos.
- `Get-PvhMssqlTlsConfigRollback` exige o original preservado separadamente, presença original, recibo estrito e bytes atuais do candidato. Recalcula o plano e compara recibo, forma, tipos, escopo e bytes completos. Somente retorna original clonado ou indicação de ausência para rollback; não grava nem remove nada. Diferença ou adulteração falha fechada.
- Em manutenção real, operador precisa validar identidade/edição do SQL, caminho e propriedade/ACL/forma de montagem, preservar bytes e metadados originais protegidos, comparar o candidato/rollback com o estado efetivo, aprovar janela de manutenção e validar hashes novamente antes de qualquer alteração. Esta prova pura não substitui autorização de reinício, inspeção do original/overlay ou recuperação independente.

## Evidência RED/GREEN

1. Teste RED iniciado antes da implementação, pin 2FE7F13DC1A208E874781977741514E12912B2ABEEADC705BA1DFC014DC4F5C6; processo PowerShell 7 exit 1, marcador exato `RED_FEATURE_MISSING: PvhMssqlTlsConfigMerge`. Apenas confirmou ausência do recurso, não comprovou execução dos casos.
2. Módulo implementado e revisado, pin **22C4CE2F8CB4DE36F4F7BB1E5505047936D0C92F940B3B15ECAE9E41E37FE263**. Primeiro GREEN exit 1: `ASSERTION_FAILED ambiguous config refused`. Diagnóstico puro da lista sintética original encontrou 32 entradas em vez de 25; o PowerShell separava expressões não parenthesizadas com + e vírgulas. Os fragmentos aceitos eram ordinais 21, 27 e 28 (sem expor conteúdo). Corrigiu-se exclusivamente o parentesamento de três expressões (CR isolado, NUL e controle), adicionando a exigência de 25 strings completas e identificação ordinal. Nada foi removido, módulo inalterado e sem relaxamento.
3. Revisão independente do teste corrigido, SHA256 **3B57C821AF0EB4D27829BEBF47D6F12B7A0EFC063F5985925BDBF124D74BDB53**. GREEN final PowerShell 7 exit 0, 1,82 s, `PURE_MSSQL_TLS_CONFIG_PASSED 102`. Inclui os 25 casos completos de ambiguidade, negativos de codificação/limites, preservação, quatro chaves exatas, idempotência, presença/ausência, recibo, adulteração, drift e rollback byte a byte.
4. Revisão final de escopo: somente módulo, teste, documento e regra de .gitattributes que conserva bytes revisados. Sem configuração real, chaves privadas, dados, credenciais, arquivos de backup ou logs brutos. Nenhum SQL, Docker, acesso de rede ou VPS foi executado. Regressão da aplicação não executada neste lote puro; não altera fonte da API ou runtime.

## Continuidade

Esta entrega complementa docs/Asaas-Production-ApiTls-SyntheticEvidence-20261227.md e o runbook de release. Ainda faltam validação estrutural e homologaçao efetiva da sobreposição Compose com entradas sintéticas, prova de saúde dos clientes SQL e isolamento de homologação/produção, inspeção autorizada do manifesto VPS, proteção e recuperação independente do backup real, acesso seguro e demais gates da integração financeira. Nenhuma publicação, migration ou ativação de Asaas está autorizada por este resultado.
