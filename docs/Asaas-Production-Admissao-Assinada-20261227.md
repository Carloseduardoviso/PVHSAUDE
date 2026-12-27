# Asaas Production — candidato de admissão assinada (27/12/2026)

O Runtime continua NO-GO. Este incremento não altera AsaasEnvironmentPolicy, AsaasProductionRuntimePolicy.PodeOperar, rotas, serviços registrados, flags, migrations ou credenciais.

## Candidato implementado

- Validação independente de envelope assinado por ECDSA P-256 e SHA-256, com assinatura P1363, domínio e formato binário canônico.
- Vinculação a SHA-256 do release, schema e configuração, identidade GUID do banco e da conta e identidade remota exata.
- Dez tipos de evidência obrigatórios e distintos: recuperação do backup, banco, ledger, TLS, conta remota, Sandbox E2E, webhook, revisão independente, plano de retorno e aprovação do operador.
- Escopo de capacidades explícito, identificador da aprovação, validade máxima de quatro horas, revogação e parada de emergência em estado explícito. Ausência ou inconsistência rejeitadas.
- O resultado aceita somente a estrutura, vinculação e assinatura do recibo para revisão. Não comprova o conteúdo dos artefatos assinados. A validação da evidência original, custódia da chave pública confiável, armazenamento/auditoria persistente, revogação e parada de emergência vivas e binding ao artefato efetivamente implantado ainda exigem implementação e aprovação. Mesmo o resultado positivo tem PodeOperar=false. Sem integração ao runtime nesta entrega.

## Verificação

- Build Release: zero avisos e zero erros após correção do namespace do teste.
- Suite nova --asaas-production-admission-candidate: 35 verificações aprovadas em Windows, exit 0, somente chave efêmera e evidências fictícias em memória.
- Regressões: preflight 24, escopo SQL 61, policy runtime 7, todos exit 0 (92 verificações). O gate original permanece fechado.
- Linux não validado nesta rodada: a imagem ASP.NET 10.0.16 anteriormente usada não está mais no cache; tentativa de execução exit 125 antes de iniciar o container. Não houve teste Linux bem-sucedido.
- RAM livre 5,73 GiB, abaixo da margem de 8 GiB da fixture SQL; RAC ativo, nenhum container SQL adicional iniciado.

## Próxima etapa

Provar a integração da admissão com a raiz de confiança independente, a leitura atual das evidências e da revogação/parada persistente, sem habilitar operações. Revalidar SQL/TLS em fixture isolada e na VPS mediante aprovação, testar Sandbox externo e somente então considerar a substituição do gate permanente. Nenhuma publicação ou alteração operacional foi realizada.
