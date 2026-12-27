# PVH — runner de ensaio SQL backup/restore (transporte fictício)

Base db0ff20b4088bc9b1e260baec5ba92fbdf32cadb. Complementa Asaas-Production-BackupRestore-Fixture.md e Asaas-Production-Release-Runbook-20261226.md. **NO-GO operacional. Nenhum SQL, Docker, TLS real, backup/restauração ou acesso externo foi executado.**

## Implementação e revisão

Entrada literal única Tools.Asaas `testar-backup-restore-runner` roda somente os testes internos, sem argumentos externos de configuração, host, comando SQL, arquivo, credencial ou mecanismo de backup. O novo runner tem transporte abstrato interno, nenhum transporte operacional registrado. Reutiliza o validador de receipts existente: Evaluate continua exigindo seis fases completas; ValidDeclaredPrefix valida cada prefixo (1–6) com as mesmas regras, sem conferir autoridade.

- Antes de aquisição: pin de plano válido em janela UTC, dois IDs de imagens SHA256 canônicos (sem tags), três amostras de RAM livre >=8 GiB, CPU 0–79%, ACTION=0 e idle workers confirmados, disco >=10 GiB, engine local/cache verificados. Estes são critérios do contrato, não telemetria real do Docker.
- Lease exato vinculado ao GUID do ensaio, label/nome de rede/volume derivado, IDs completos canônicos distintos de rede/containers, correspondência de imagens, rede interna, ausência de binds, volume exclusivo e recursos próprios. A futura aquisição concreta é transacional e deve desfazer somente recursos que conseguiu criar; um lease inválido jamais é usado para excluir objetos.
- Antes de cada efeito verificar validade temporal/cancelamento e confirmar novamente ownership + guarda de recursos; três probes TLS: negativos de CA desconhecida e SAN incorreto (somente resultado CertificateRejected é aceitável, nunca timeout/falha genérica), depois positivo com CA confiável. Só então as seis fases na ordem fixa. Receipt inválido interrompe imediatamente antes da próxima fase, inclusive VERIFYONLY antes de RESTORE.
- Em cancelamento, expiração, falha ou exceção, a fase seguinte não executa; finally tenta uma única liberação de lease validado independentemente do token cancelado, com revalidação de propriedade delegada ao futuro transporte. Falha/exception de limpeza impede conclusão. Não imprimir mensagens de exceção nem dados/configuração. DeclaredFixtureComplete e CleanupConfirmed somente representam conclusão declarada pelo transporte fictício; OperationalBackupVerified, TlsActuallyVerified e CanOperate sempre false.
- Nenhuma declaração/booleano fornecido pelo chamador substitui evidência real, autorização, isolamento do sistema ou comprovação de propriedade. Futuro transporte deve executar guardas e verificação concretas, com deadlines próprios e prova de cleanup. Não fornecer transporte operacional para este método.

## Evidência RED/GREEN

RED: guarda RAM8921344/8902848/8899592 KiB CPU5/18/17%, ACTION0, um worker comprovadamente ocioso, disco152GB. Restore exclusivamente cache local exit0 (308ms), build Release 2,59s exit1, 0 avisos, 15 erros CS0246 esperados pelos tipos runner/lease/transport/probes inexistentes. Sem SQL/Docker/rede.

GREEN: guarda RAM8828332/8825024/8827524 KiB, CPU6/16/29%, ACTION0, um worker ocioso comprovado, disco152GB. Build Release 3,89s exit0, 0 avisos/0 erros, sem restore novo. Contagens excluem linhas de resumo:

| Suite | Aprovados | Falhas |
| --- | ---: | ---: |
| testar-backup-restore-runner | 46 | 0 |
| testar-backup-restore-fixture | 77 | 0 |
| testar-sql-producao | 19 | 0 |
| testar-auditoria-sql | 8 | 0 |
| testar-configuracao | 18 | 0 |
| testar-producao | 17 | 0 |
| **Total** | **185** | **0** |

Os 46 cenários verificaram sequência com nove guardas, rejeição de planos/imagens/recursos/ownership inválidos, CA/SAN negativos e erro genérico não aceito, positivo recusado, receipts source/VERIFYONLY incorretos ou faltantes, exceções em cada fase, falha/exception de cleanup, expiração e cancelamento antes/depois de efeito. Os resultados simulam o contrato, não o SQL real.

## Próximo incremento concreto (não mais um transporte fictício)

Preparar um executável/runner restrito para **somente** ambiente Docker local e SQL Server 2022 descartável. Nenhum comando Docker operacional é exposto neste incremento. A observação local anterior encontrou docker.exe, contexto desktop-linux de named pipe local, mas Docker Server version exit1; engine indisponível e cache não verificável. Não iniciar Docker Desktop sem autorização própria: pode iniciar containers existentes automaticamente, consumir RAM/CPU e afetar ambiente do responsável. Não alterar LogLens/RAC, não parar serviços/containers nem alterar configurações Docker. Depois da autorização de startup, verificar engine/contexto local, imagens SQL Server 2022 e cliente Linux com ODBC18/sqlcmd/openssl ou utilitários CA adequados, por digest/ID exato presente no cache; sem pull/download. Se client/base necessários ausentes, parar e solicitar decisão separada. Reutilizar a ideia do ensaio RAC TLS previamente validado, não seu ambiente ou credenciais.

Plano técnico da implementação real (aguarda revisão/slot):

1. Harness privado com input **somente** manifesto de imagens por digest aprovado e GUID interno gerado; nenhuma opção de alvo, caminho, senha, URL, nome de banco externo ou passagem de SQL livre. Validar contexto local named pipe; negar env DOCKER_HOST/DOCKER_CONTEXT divergente. Preflight de RAM/CPU/idle/disco antes de criação e novos efeitos. Registar quantidade/identidade dos recursos próprios e preservar serviços/contêineres alheios; não consultar secrets. Limitar quota CPU/memória e tempo total; se engine não estiver disponível, parar.
2. Criar rede interna com alias SAN derivado do run, labels próprias, volume exclusivo de dados/backup e container SQL por ID de imagem local pinado, `--pull never`, sem porta/bind, sem volumes do RAC/PVH, sem acesso externo. Adquirir objetos em sequência e registrar seus IDs imediatamente; verificar local/network internal/driver/membership/labels/mount/config de forma sanitizada. Nenhum inspect bruto com env/segredos; ownership provado por IDs e labels, confirmar volume exclusivo por nome/label/driver e ausência de novos consumidores.
3. Gerar CA/server cert exclusivamente efêmeros em diretório privado ACL restrito no host autorizado ou container privado de geração, SAN exato do endpoint .fixture.invalid, configurar force encryption e TLS moderno **somente** no servidor descartável. Transferir exclusivamente artefato necessário, chave do servidor com ACL restrita, CA pública para cliente descartável. Não instalar CA no host. Credencial sintética aleatória entregue por arquivo protegido/stdin em memória e lida por entrypoint fixo; não argv, env da configuração Docker inspectável, logs ou Git. Provar CA errada sem trust store, SAN errada com CA válida e alias alternativo isolado, positivo com CA/SAN esperadas, recusar conexão não TLS. Classificar apenas erros de validação de certificado explicitamente identificados; não imprimir erro bruto. Confirmar nome e identidade da instância antes de criar source.
4. Transport Execute: consultas/batches fixos (parâmetros onde suportados, identificadores construídos exclusivamente por GUID), origem nova e marcador sintético; verificar identidade e schema fingerprint, ausência do destino/arquivo. COPY_ONLY + CHECKSUM para caminho novo em volume próprio, header/filelist source confirmados, tamanho/hash estáveis; VERIFYONLY + CHECKSUM e rehash, restore para banco/dados/log exclusivos com MOVE e sem REPLACE, verificar DB_NAME/marker/schema e DBCC CHECKDB; rehash artefato antes/depois, prova de origem inalterada e limpeza do destino. Usar SQLCMD -N sem -C ou SqlClient Mandatory/Strict explícito e TrustServerCertificate=false, sem segredo argv, tempo/cancelamento limitados. Nunca ocorrerá uso de backup real, dados de paciente, conta Asaas, tráfego real.
5. Transporte gera receipts somente com evidência observada, não permite que declaração do runner seja confundida com sucesso real. Feedback sanitize fixo e timestamps; conservar hash/exatos metadados aprovados (sem dados/segredos), plan prefix gate antes de cada fase. Falhas antes/depois de aquisição, CA/SAN, path/target/receipt, corrupção de cópia própria e destino existente testadas; não executar restore em artefato ou alvo divergentes. Cleanup finally revalidar ownership e omitir recursos discordantes (sinalizar manual blocker), remover exclusivamente recurso adquirido; inventário final zero recursos próprios, sem interromper ambiente fora da fixture.
6. Separar ensaio real em janela exclusiva autorizada e sob guardas acima. Documento e código revisados antes de execução. Uma vez validado, registrar evidência concreta (SQL 2022 build, cert digest/SAN, fases checksum/verify/restore/DBCC/origem preservada, elapsed time e cleanup) sem alegar backup real. Se engine indisponível, falta imagem, RAM insuficiente ou certificate failure permanecer, adiar; LocalDB sem TLS real não substitui o ensaio.

Backups reais do VPS permanecem bloqueados pela falha verificada do ODBC18 com certificado não confiável; autorização de backup não autoriza bypass, manutenção TLS, migração, implantação ou ativação financeira.
