# SDD ledger — plan: docs/superpowers/plans/2026-12-10-menus-credenciamento-dinamicos-plan.md

Task 1: núcleo da entidade e configuração EF implementados; build da solução aprovado com 0 erros.
Task 2: migration `20261210201510_MenusCredenciamento` gerada; aplicação em banco não executada.
Task 3: API administrativa e serviço de menus implementados; build da API aprovado.
Task 4: client Web, controller e tela administrativa de criação/listagem implementados; build Web aprovado.
Ruling: manter `TipoCredenciado` temporariamente — preserva compatibilidade enquanto o vínculo dinâmico é integrado aos fluxos de credenciado.
Pendente: integrar `MenuCredenciamentoId` aos DTOs, entidade e formulários de cadastro/edição; atualizar portal público; adicionar testes específicos e atualizar navegação administrativa.
