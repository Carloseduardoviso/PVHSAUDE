# PVHSAUDE — desenvolvimento Asaas isolado (26/12/2026)

## Base e limites
- Cópia Git isolada da main pública `8ea2eac674c58316713c1b68d5d1a6d670ca6feb`.
- Nenhuma alteração no PC Windows, main remota, VPS, banco de produção, registros de pacientes, credenciais ou conta Asaas.
- Os testes usam dados fictícios e handlers HTTP em memória. O Sandbox existente foi preservado. A política que impede `Asaas:Enabled=true` em Production permanece ativa.

## Incremento 1 — identidade, vinculação e consulta Production
- Novas fábricas explícitas de cliente e cobrança distinguem Sandbox e Production; somente novas entidades, sem reclassificar legados ou alterar o schema. A criação de objetos não vale como reserva SQL ou autorização financeira.
- Cliente HTTP Production com apenas GET, sem rota/worker consumidor, sob opt-in `Asaas:Production:ReadOnlyProbeEnabled` e exigência de `Asaas:Enabled=false`, flags Sandbox explicitamente desligadas, chave exclusiva Production e identidades internas distintas.
- Antes da consulta, exige vínculos Production, cliente/cobrança já vinculados e coerência da origem de adesão. Consulta primeiro a identidade e aprovação remota da conta, depois confronta id, cliente, referência, valor, meio e estado de exclusão da cobrança. Status é exclusivamente consultivo. Sem confirmação de marcador SQL, sem baixa, ativação de carteirinha ou conclusão de homologação.
- Endpoint fixo HTTPS por ambiente; sem redirects, cookies, proxy, logging HTTP identificável, fallback ou retry; resposta limitada a 64 KiB, JSON sem campos duplicados e prazo de 20 segundos.
- Dependência transitiva vulnerável Microsoft.Bcl.Cryptography 10.0.2 fixada em 10.0.16 (CVE-2026-128145). Restore do projeto de testes confirmou 10.0.16 nos 7 grafos que utilizam esse pacote; sem aviso NU1903 após o ajuste. A versão do runtime no ambiente real ainda deve ser verificada.

## Evidências
- SDK .NET 10.0.405 e runtime 10.0.16 em computador Linux isolado.
- RED: política permitia optar por probe Production em Sandbox; falha reproduzida. RED: inexistência de fábrica explícita para novas entidades; falha reproduzida.
- Build Release da API, Web e dependências via Usuario.FormTests: zero erros, zero avisos.
- 8 suítes offline selecionadas, 203 verificações aprovadas: ambientes 45, Production consulta 26, Asaas 56, checkout 18, disponibilidade 4, parcelamento 31, probe 9, diagnóstico 14.
- Não executados: LocalDB Windows/SQL Server, suites SQL, ensaios externos Asaas ou startup operacional. Não foi possível executar graphify update pois a CLI não está instalada na cópia Linux. O grafo versionado não foi modificado.

## Próximos passos e trava de produção
1. Adaptar reserva persistente para vinculações Production no banco exclusivo, com marcador/conta verificados na mesma transação, bloqueios, conciliação por externalReference e nenhum reenvio após resultado incerto.
2. Completar emissão e reconciliação segregadas (PIX, boleto e cartão hospedado), com idempotência, eventos autenticados, controle de baixa e estorno; nenhum envio automático real nesta fase.
3. Homologar os fluxos Sandbox em ambiente de teste autorizado, com backup/rollback, webhooks HTTPS e evidência do SQL. Revisar os registros históricos e o delta de migrations.
4. Antes de go-live, remover e rotacionar as credenciais historicamente versionadas mencionadas em `Asaas-GoLive-Decision-20261212.md`; não imprimir/copiar valores. Verificar runtime do ambiente publicado.
5. Avaliar prontidão e solicitar aceite de implantação/ativação Production específico. Nenhuma transação real autorizada por este documento.

Fontes oficiais: https://docs.asaas.com/docs/sandbox ; https://docs.asaas.com/docs/receba-eventos-do-asaas-no-seu-endpoint-de-webhook ; https://docs.asaas.com/docs/general-best-practices ; https://github.com/dotnet/runtime/security/advisories/GHSA-jhxf-6qff-p2jg .

## Incremento 2 — contrato de emissão avulsa por ambiente
- `AsaasCobrancaAvulsaPayloadPolicy` prepara exatamente os cinco campos externos (customer, billingType, value, dueDate, externalReference) de PIX, boleto e cartão hospedado; não recebe dados de cartão, não faz HTTP, não altera banco.
- Sandbox passou a usar o contrato na emissão avulsa existente; requisições mantêm campos/semântica. Production só prepara payload a partir de novas entidades Production, vínculo remoto de cliente e origem coerente. Uma reserva incerta, já vinculada, parcelada ou com cliente de ambiente diverso é recusada; esta preparação não substitui a reserva financeira persistente.
- RED confirmado no Sandbox: ID com prefixo `pay_` era enviado como cliente em HTTP simulado. GREEN: bloqueio antes da transmissão; sem rede real.
- Build Release repetido: zero erros/avisos. 9 suítes offline: 216 verificações PASS (ambientes 45, consulta Production 26, payload 12, Asaas 57, checkout 18, disponibilidade 4, parcelamento 31, probe 9, diagnóstico 14).
- Sem POST Production, sem novo endpoint financeiro, sem ativação de produção, sem alterações no servidor ou base real. Próxima integração: reserva SQL segregada com verificação do marcador no contexto transacional e provas de concorrência/rollback/resultado incerto. Necessita SQL Server descartável; LocalDB não disponível nesta máquina Linux.
