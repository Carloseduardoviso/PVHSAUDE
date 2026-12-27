# Asaas Production - historico SQL candidato (27/12/2026)

Estado: candidato de esquema e adaptador, validado somente em LocalDB descartavel. Nao registrado no DI, nao incluido no catalogo EF e nao aplicado em producao.

- Historico append-only de checkpoints por aprovacao e sequencia, com identidade de banco/conta, digests canonicos e parada terminal.
- Procedimento SQL com transacao propria, trava exclusiva, validacao do marcador Production e durabilidade imediata; replay identico nao duplica linhas.
- Trigger impede update/delete; rollback do DDL recusa descartar historico nao vazio. Testado rollback/reaplicacao somente com tabela vazia.
- Identidade SQL sintetica com EXECUTE pode chamar o procedimento e nao pode ler/excluir o historico diretamente.
- Adaptador utiliza o mesmo procedimento no ensaio e no caminho operacional candidato. O caminho operacional exige primeiro a policy independente (sempre false), e depois validacao de alvo/TLS e identidade; nao abre conexao na versao atual. O caminho de ensaio e restrito a LocalDB e catalogo GUID proprio.
- Nenhuma migracao EF foi registrada: catalogo de 61 migrations tem checagens de integridade nos ensaios TLS. Integracao futura deve atualizar o catalogo revisado sem ampliar o alvo historico de 60 migrations.

Validacao Release: zero erros e avisos. Seis suites exit 0: procedimento SQL 26, checkpoint SQL 25, controle 31, admissao 35, escopo SQL puro 60 (mais linha de resumo), policy runtime 7. Total 184 verificacoes. Fixtures removidas. Primeiro ensaio do procedimento (21) nao somado.

Limites: trigger e papeis SQL nao protegem contra administrador privilegiado, restauracao de backup antigo ou perda do banco. Necessaria ancora de continuidade independente, homologacao TLS/container SQL, revisao da migration e do principal SQL de producao, integracao de autoridade assinada, testes e autorizacao da janela. Nao houve deploy, migracao operacional nem cobranca real.
