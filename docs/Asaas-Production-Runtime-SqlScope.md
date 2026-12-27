# Asaas Production: convergencia do escopo SQL antes de abrir conexao

Base c144fbe02e361e1d29f6180b8b92aff40ab8b7c0. Incremento P1 local da etapa 1 descrita em Asaas-Production-SqlAudit-TLS.md, sem alterar o gate financeiro. **NO-GO permanece: PodeOperar => false.**

## Regras implementadas / review

- Compartilhamento do parser estrito, TLS e guardas de alvo/identidade entre preflight declarativo da API, ferramenta de auditoria e escopo operacional. Comparacao literal do host/catalogo declarado, sem LocalDB, sistema, homologacao, Sandbox ou banco de fixture, aliases duplicados, override de attach/failover/certificado/hostname/network/SPN, PersistSecurityInfo=true. TLS explicitamente Mandatory/True ou Strict com TrustServerCertificate=False. Identidade integra sem credenciais adicionais, ou usuario SQL declarado diferente de sa e senha nao vazia, sempre com autenticacao suportada.
- Runtime valida separadamente a string bruta declarada e a efetiva do EF antes da abertura, com conexao fechada. Nao aceita normalizacao que apague duplicidades, modo ReadOnly, outra identidade, credencial ou configuracao efetiva. Digests de senha sao comparados em tempo fixo e zerados; nao impressos nem persistidos. Comparacao restante no builder sem a senha. Revalida nome/catalogo apos abertura. Ramo descartavel LocalDB preservado; nao convertido em prova operacional TLS.
- Ferramenta continua catalogo PVHSAUDE fixo, ReadOnly, ConnectTimeout=5, Pooling=false e consulta metadata-only anterior; falhas nao retornam IDs ou connection string.
- Nenhuma mudanca em DI, configuracao real, runtime policy, flags, migrations, permissoes, integracao financeira ou deploy. Declaracao de identidade separada nao comprova privilegios efetivos nem confianca TLS, nem autoriza transacao.

## RED / GREEN offline

RED Tools: 47/52 aprovados, cinco falhas esperadas (sa/SA, credencial vazia/conflitante, PersistSecurityInfo=true). Build 3,77s, 0 avisos/erros. Harness de FormTests inicialmente encontrou classe interna inacessivel; corrigida somente reflexao no teste, sem expor API. RED comportamental seguinte: metodo validador interno ausente, falha esperada; build 9,54s, 0 avisos/erros.

GREEN Tools: guard CPU7/10/12%, RAM13725216/13700812/13700644 KiB, ACTION0, seis workers idle estaveis, disco150GB; Release 3,39s, 0 avisos/erros. GREEN API/FormTests: guard CPU10/19/8%, RAM13757452/13738328/13728180 KiB, ACTION0, seis idle estaveis, disco150GB; Release 15,45s, 0 avisos/erros. Somente cache local, sem restore novo no GREEN.

| Suite | Aprovados | Falhas |
| --- | ---: | ---: |
| testar-sql-producao | 52 | 0 |
| testar-backup-restore-fixture | 77 | 0 |
| testar-backup-restore-runner | 46 | 0 |
| testar-auditoria-sql | 8 | 0 |
| testar-configuracao | 18 | 0 |
| testar-producao | 17 | 0 |
| --asaas-production-sql-scope | 60 | 0 |
| --asaas-production-preflight | 24 | 0 |
| --asaas-production-preflight-cli | 13 | 0 |
| --asaas-ambientes | 45 | 0 |
| --asaas-production-runtime-policy | 7 | 0 |
| **Total** | **367** | **0** |

Testes puros e processos ficticios; nenhuma conexao SQL (inclusive LocalDB), rede, dados reais ou Asaas. Codigo examinado, diff --check aprovado. Build Release local nao representa imagem publicada, runtime real nem homologacao financeira.

## Bloqueios reais

Ensaio concreto TLS+backup/restauracao sintetica ainda requer janela segura e coordenacao; tentativas anteriores pararam antes de SQL. Certificado/confianca SQL operacional ainda pendente, backup/restauracao independente real nao comprovados. Destino F independente do disco principal foi autorizado, mas transporte seguro e enclave licenciado de restauracao ainda pendentes; nao enviar backup em claro ou usar SQL Developer sintetico para dados reais. Manutencao TLS somente apos ensaio e protecao de rollback autorizada; nenhuma mudanca operacional realizada. Evidencias de conta, token, identidades/permissoes efetivas, Sandbox, revogacao e gate de admissibilidade real permanecem abertas. Nao habilitar Asaas real por estes testes.
