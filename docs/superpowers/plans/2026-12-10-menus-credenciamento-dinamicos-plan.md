# Menus dinâmicos de credenciamento Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (recommended) to implement this plan task-by-task.

**Goal:** Substituir o enum fixo de tipos de credenciamento por menus e submenus administráveis, disponíveis nos formulários de credenciamento e no portal público.

**Architecture:** Criar uma entidade hierárquica `MenuCredenciamento` com `MenuPaiId`, vínculo obrigatório em `Credenciado` e APIs/clients para administração e consulta pública. A Web Admin gerenciará a árvore e os formulários carregarão apenas itens ativos; a migração preservará os valores atuais.

**Tech Stack:** ASP.NET Core, Entity Framework Core, SQL Server, Razor Views, clientes HTTP existentes e testes C# em `tests/Usuario.FormTests`.

**Spec:** `docs/superpowers/specs/2026-12-10-menus-credenciamento-dinamicos-design.md`

## Global Constraints

- Não apagar fisicamente menus utilizados por credenciamentos.
- Não permitir seleção de menu/submenu inativo em novos vínculos.
- Manter compatibilidade com os dados existentes durante a migration.
- Não liberar cadastro de múltiplos menus por credenciamento nesta etapa.
- Seguir os padrões de controllers, services, clients, ViewModels e migrations já existentes.

## Review Focus

- Menu pai com filhos: deve aparecer como agrupador e não ser perdido na consulta pública.
- Menu sem filhos: deve ser selecionável e exibido diretamente.
- Desativação de item utilizado: deve preservar vínculos e removê-lo apenas de novas seleções/publicação.
- Duplicidade de nome no mesmo nível: deve ser rejeitada sem afetar outro nível.
- Migration em dados legados: cada valor antigo deve resultar em um item válido e vínculo preservado.

### Task 1: Modelar entidade e vínculo de domínio

**Files:**
- Create: `src/Domain/Entities/MenuCredenciamento.cs`
- Modify: `src/Domain/Entities/Credenciado.cs`
- Create: `src/Infra/Infra.Data/Config/MenuCredenciamentoConfig.cs`
- Modify: configuração de `Credenciado` existente
- Test: `tests/Usuario.FormTests/MenuCredenciamentoTests.cs`

**Interfaces:**
- Produces: entidade com `Id`, `Nome`, `MenuPaiId`, `Ativo`, `Ordem`, navegação de filhos e vínculo do credenciamento.

- [ ] Escrever testes para menu independente, submenu, nome inválido/duplicado e vínculo único.
- [ ] Executar os testes e confirmar falha pela ausência da entidade/relacionamento.
- [ ] Implementar entidade, regras e configuração EF Core seguindo as entidades existentes.
- [ ] Executar os testes de domínio e persistência e confirmar aprovação.

### Task 2: Adicionar migration e compatibilidade dos dados existentes

**Files:**
- Modify: `src/Domain/Entities/Credenciado.cs`
- Modify: `src/Infra/Infra.Data/Migrations/ContextModelSnapshot.cs` via ferramenta EF
- Create: nova migration em `src/Infra/Infra.Data/Migrations/`
- Test: `tests/Usuario.FormTests/MenuCredenciamentoTests.cs`

**Interfaces:**
- Consumes: valores atuais de `TipoCredenciado`.
- Produces: tabela de menus, coluna de vínculo em `Credenciado` e carga inicial idempotente dos menus legados.

- [ ] Adicionar teste que verifica a carga/mapeamento dos valores legados e a preservação do vínculo.
- [ ] Executar o teste para confirmar falha antes da migration.
- [ ] Criar a migration e o mapeamento de compatibilidade sem aplicar em banco de produção.
- [ ] Executar testes em banco LocalDB temporário e confirmar que os dados são preservados.

### Task 3: Implementar serviço/API administrativa de menus

**Files:**
- Create: `src/Application/ViewModels/MenuCredenciamentoVm.cs`
- Create/modify: interfaces e serviço de aplicação de menus seguindo o padrão existente
- Create: controller API administrativa de menus
- Create: client Web para menus
- Test: `tests/Usuario.FormTests/MenuCredenciamentoApiTests.cs`

**Interfaces:**
- Produces: operações autenticadas para listar árvore, criar, editar, ativar/desativar e ordenar.

- [ ] Escrever testes para autorização, CRUD, duplicidade, pai inexistente e desativação com vínculos.
- [ ] Executar testes e confirmar falha.
- [ ] Implementar endpoints/serviço com validação no servidor e transações existentes.
- [ ] Executar a suíte específica e confirmar aprovação.

### Task 4: Criar tela administrativa de menus

**Files:**
- Create: `src/Web/Areas/Administracao/Controllers/MenuCredenciamentoController.cs`
- Create: `src/Web/Areas/Administracao/Views/MenuCredenciamento/Index.cshtml`
- Create: `src/Web/Areas/Administracao/Views/MenuCredenciamento/Create.cshtml`
- Create: `src/Web/Areas/Administracao/Views/MenuCredenciamento/Edit.cshtml`
- Modify: menu de navegação administrativa
- Test: `tests/Usuario.FormTests/MenuCredenciamentoInterfaceTests.cs`

- [ ] Escrever testes que comprovem criação de menu sem filhos, criação de submenu e presença dos itens na tela.
- [ ] Executar testes e confirmar falha.
- [ ] Implementar telas com árvore, formulário, estado ativo e ordem.
- [ ] Executar testes de interface e validar HTML/rotas.

### Task 5: Integrar menus aos formulários de credenciamento

**Files:**
- Modify: `src/Application/ViewModels/CredenciadoVm.cs`
- Modify: `src/Application/ViewModels/CredenciadoEntradaVm.cs`
- Modify: `src/Web/Areas/Administracao/Controllers/CredenciadoController.cs`
- Modify: `src/Web/Areas/Administracao/Views/Credenciado/_Form.cshtml`
- Modify: cliente/DTOs de credenciado
- Test: `tests/Usuario.FormTests/CredenciamentosCarouselTests.cs` ou novo teste específico

- [ ] Escrever teste para verificar que menus e submenus ativos aparecem no Create e no Edit, e inativos não aparecem.
- [ ] Executar teste e confirmar falha.
- [ ] Implementar carregamento hierárquico e vínculo por `MenuCredenciamentoId`.
- [ ] Executar os testes de cadastro/edição e confirmar aprovação.

### Task 6: Integrar hierarquia ao portal público

**Files:**
- Modify: serviços/DTOs de consulta pública de credenciados
- Modify: controller e views do portal de credenciamentos
- Test: `tests/Usuario.FormTests/CredenciamentosCarouselTests.cs`

- [ ] Escrever testes para menu independente, menu pai com submenu e item inativo.
- [ ] Executar teste e confirmar falha.
- [ ] Implementar agrupamento e renderização da árvore pública sem expor itens inativos.
- [ ] Executar regressão do portal e confirmar aprovação.

### Task 7: Verificação integrada e atualização do grafo

- [ ] Executar build Release da solução sem avisos.
- [ ] Executar a suíte de menus e as regressões de credenciamento.
- [ ] Executar `git diff --check`.
- [ ] Executar `graphify update .` para atualizar o mapa do projeto.
- [ ] Revisar migration, autorização e comportamento com dados legados antes de declarar concluído.
