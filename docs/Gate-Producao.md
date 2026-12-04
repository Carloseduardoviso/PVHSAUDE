# Gate de liberação para produção

## Inventário confirmado no código
- API: wwwroot/uploads/credenciados; Web: wwwroot/uploads/logo-portal. Preservar ambos integralmente durante atualização. Não substituir as pastas por publicação limpa sem cópia e restauração verificadas.
- Auditoria da API: AuditoriaSeguranca__Diretorio configurável; padrão logs/seguranca dentro do ContentRoot. Definir diretório persistente com acesso restrito.
- Data Protection: API registra AddDataProtection sem caminho explícito; Web utiliza autenticação por cookies. Confirmar persistência, proteção e permissões das chaves sob a identidade definitiva antes de trocar aplicações ou pools.
- API executa Database.MigrateAsync na inicialização. Não iniciar contra produção antes da aprovação do backup e das migrações.
- ForwardedHeaders contém proxies fixos 172.29.0.3 (API) e 172.28.0.2 (Web). Revisar conforme topologia definitiva; não confiar indiscriminadamente em cabeçalhos encaminhados.
- Configurações Development continuam versionadas. Transferência protegida e eventual rotação de credenciais reais permanecem pendentes.

## Checklist obrigatório antes de liberar
- [ ] Servidor, sistema operacional, hospedagem e URLs definitivas confirmados.
- [ ] Runtime .NET 10 atualizado e HTTPS válido.
- [ ] Identidades de execução, permissões mínimas e chaves persistentes verificadas.
- [ ] Configuração externa de conexão SQL, JWT, SMTP e Api__BaseUrl validada.
- [ ] Backup SQL restaurado em ambiente isolado; uploads e chaves preservados.
- [ ] Migrações revisadas em cópia representativa; plano de rollback aprovado.
- [ ] Testes de SMTP, confirmação, recuperação e QR em aparelho físico concluídos.
- [ ] Aceite formal do cliente registrado conforme Aceite-Funcional.md.
- [ ] Janela de manutenção e autorização explícita de publicação registradas.
- [ ] Monitoramento e teste de disponibilidade após implantação definidos.

## Decisão atual
NÃO LIBERADO PARA PRODUÇÃO. A homologação local foi aprovada, mas os itens acima não foram verificados no servidor definitivo. Não houve alteração de credenciais, serviços ou banco de produção. Docker não é obrigatório; Asaas real permanece desabilitado.