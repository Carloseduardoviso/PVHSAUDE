# PVH — validação estrutural sintética do Compose (27/12/2026)

Resultado do modelo puro: **PURE_TLS_COMPOSE_STRUCTURE_PASSED 139** (PowerShell 7, exit 0, 7,06 s). O Compose efetivo **ainda não foi invocado**. Gate operacional NO-GO.

Base local 2ccbcedc151b5cfc5234e1ed0d98841cb1e8794c; worktree isolada. O modelo fixo tem seis serviços sintéticos (SQL, bootstrap, migrator, API, Web, Caddy) e explicita topologia, dependências, aliases, variáveis, volumes, secret fictício, healthcheck e alvos. Todas as imagens são identificadores artificiais em fixture.invalid. Nenhum arquivo da VPS foi lido. Os arquivos de cert/key/health são **placeholders que não são certificados, chaves ou credenciais**. Não iniciar ou compilar esta stack.

- RED antes da implementação: teste CBD411BF2042C2FE6D20ACE903FDB33B2DC6EE818071D8926FB8CFE0A2CBD935, AST válido, PowerShell 7 exit 1, marcador RED_FEATURE_MISSING: PvhTlsComposeStructuralValidator. Apenas confirma ausência do recurso.
- GREEN: módulo scripts/PvhTlsComposeStructuralValidator.psm1 SHA256 820968E9845B1D89693E5DDD879A34CF8E5260B32860E46F00136A35BC127443, mesmo teste pin; revisão independente; exit 0, 139 verificações. Modelos esperados escritos à mão e verificados pelo validador independente; não são saída de Docker Compose.
- JSON limitado a 131072 chars, profundidade 24, 4096 nós e arrays 128; rejeita chaves duplicadas/case collision. Compara modelos fixos e completos; nenhuma baseline fornecida pelo chamador se torna autoridade. Ordem de propriedades JSON não é semântica, arrays e tipos permanecem exatos.
- Imagens imutáveis artificiais; somente os dois volumes nomeados sintéticos originais e três binds TLS estritos e somente leitura. Sem portas host, privilégio, build herdado, aliases/ambiente adicionais ou redes externas. Identidade SQL e flags financeiras/migrations explícitas, healthcheck ODBC 18 -N sem -C, sem senha em argv, bootstrap/migrator sentinel exit86 no restart. Web/Caddy inalterados. Plano sintético somente SQL seguido de API com --no-deps --no-build --pull never, nunca execução genérica. O validador não executa nem autoriza plano.
- Limites: não comprova comportamento real de !reset, merge/renderização efetiva, startup de serviços, identidade VPS, saúde operacional, dados ou backup. O executor config-only será revisado separadamente e não permite pull/build/up, não usa credenciais, Docker context ou daemon real. Qualquer incompatibilidade deve ser registrada por caminho/categoria, sem valores de saída, e revisada antes de modificar o modelo.

Referências dos modelos: tests/PvhTlsComposeStructuralFixture/normalized-baseline.json SHA B440C45948589EE89ADE07F60B91BC4293BDA05C814A49EBC93D226249B865D0; normalized-candidate.json SHA BCC575B945D175E68B96CE91660DED1AEBC0F5521F9D2DAD3465CA7267BCF9D2. Overlay exato inerte SHA 5FFB4DE2FE01B1C24691C85524C54FD64CFB03BD81A518DA8599A39E663C85A7. Nenhum SQL, Docker, rede ou alteração operacional realizado neste lote puro.

## Renderização efetiva sintética — execução config-only aprovada

Todas as quatro tentativas usaram o executável Compose oficial local fixado SHA256 6E1408A97665F7AF886F6E84F9014968D7051BF617F45456EE731DCCC0969A22, processo direto com argumentos explícitos project-name/project-directory/env-file e os arquivos inertes, somente `config --format json`. Ambiente do processo limpo e allowlist fixa sintética, DOCKER_CONFIG vazio em diretório descartável e DOCKER_HOST apontado para pipe GUID inexistente. Sem engine real, pull, build, up, SQL ou rede; stdout/stderr limitados, sem exposição bruta. Somente caminho/categoria de divergência fixos, limpeza escopada dos temporários.

| Fase | Evidência | Resultado |
|---|---|---|
| V1 config | runner 8C04187CF97A5763710D7A67A495649E97E28DD1BDD38C38B78A93E5458ABB54 | Baseline e candidato exit 0, sem stderr; validator exit 2 MODEL_MISMATCH: valores padrão, contexto Windows, duração do healthcheck e tipo de command. CleanupConfirmed=true. |
| V2 diagnóstico | runner 3C989F79DD6FAD9C6C5F67F487F055B6997A3547E114193B79370A48BEAD5EB8 | Ambos config exit 0; validator exit 2. Comandos bootstrap/migrator COMMAND_NULL:SENTINEL_EXACT, não aceitos; health 90s equivalente, context slash equivalente, IPAM vazio e nome de secret sintético, extras de serviços desconhecidos. CleanupConfirmed=true. |
| V3 revisão | runner 3F1D58C1908674715F32F3977C46565FA6365EA71FD14EA783E44E596AE8E530 | Ambos config exit 0; validator original exit 2 apenas defaults conhecidos; nenhum UNKNOWN_EXTRA nem diferença em bootstrap/migrator: command=[] + sentinel exatos. CleanupConfirmed=true. |
| V4 final | runner CC37AC1B7DA63438EC0185BF60679F67BD75F0BE452E2EBACFBDDF528BCD8477 | **SYNTHETIC_COMPOSE_CONFIG_PASSED**, COMPLETE, BaselineExit=0, CandidateExit=0, stderr false ambos, Differences=[], SyntheticStructureVerified=true, CleanupConfirmed=true, LiveVerified=false, CanOperate=false; processo exit 0. |

No V2 corrigiu-se somente a função diagnóstica de barra Windows e no V3 somente resolução canônica do caminho da revisão antes de qualquer execução correspondente. Original overlay permanece intacto (SHA256 5FFB4DE2FE01B1C24691C85524C54FD64CFB03BD81A518DA8599A39E663C85A7). Revisão sintética separada tests/PvhTlsComposeStructuralFixtureRevision/overlay.explicit-empty.yaml.INERT SHA256 **F0F131D112BD13498027367FC0B9C7DB02ED22EE465764F475477BBDEFB955A3**, exatamente duas substituições de `command: !reset []` por `command: []`, reversão textual exata. Isso preserva a intenção de não herdar command; a renderização do original produz null, enquanto a revisão produz arrays vazios e entrypoint sentinel exato. Referências oficiais: [Container specification](https://docs.docker.com/reference/compose-file/container-spec/) (command vazio substitui CMD, null não é equivalente) e [Merge Compose files](https://docs.docker.com/reference/compose-file/merge/) (shell command override, reset default/null).

### Validator normalizado V2

Após diagnóstico V3, somente as representações constatadas foram incluídas no modelo estrito:

- command:null e entrypoint:null apenas em SQL/API/Web/Caddy baseline e candidate, para defaults de imagem não modificados; baseline bootstrap/migrator apenas entrypoint:null, candidate obrigatório command=[] e entrypoint sentinel.
- network ipam={} exatamente, nome do secret sintético exatamente pvh_tls_structural_fixture_pvh_tls_health_password.
- Duração apenas 90s / 1m30s / 90000ms nos dois caminhos específicos do start_period do SQL; caminho baseline build.context apenas equivalência de barras do Windows para a mesma raiz sintética exata, sem equivalência de caso, traversal ou aceitação de outra raiz.
- Todo o restante do modelo, tipos, arrays, aliases, volumes, flags, nomes, imagens, healthcheck, plano de alvos e parser limitado continua fail-closed. Nada fora das representações verificadas passa.

| Artefato V2 | SHA256 |
|---|---|
| scripts/PvhTlsComposeStructuralValidator.NormalizedV2.psm1 | 3CC46993314F89EAEEB36764655A3F7EED1428673BCFFA5C9671B441F97CCD7D |
| scripts/Test-PvhTlsComposeStructuralValidator.NormalizedV2.ps1 | A8CE3B6D090D81B2A03807E323E2343593CE633F9FD35F54C5B4102C48EBE1EB |
| tests/PvhTlsComposeStructuralFixtureRevision/normalized-baseline-v2.json | E5FA842113225876DCFCEE7F23F4D3B24B061BF84D40FA760FD4EB436ADA422B |
| tests/PvhTlsComposeStructuralFixtureRevision/normalized-candidate-v2.json | 368ABA42141F741FD28A315B530195704F34F7CF089265B4B57DFE45B8789597 |

Regressão PowerShell 7 após V2: suite original **139/139** novamente aprovada, normalizada **228/228** aprovada (inclui 139 casos anteriores e 89 adicionais, não somados como casos únicos). Dois exit 0, revisão independente dos pins. Negativas adicionais incluem rejeição legada do modelo normalizado, defaults non-null/ausentes, manutenção null/empty string/nonempty/ausente, duração/path/IPAM/secret inválidos. Nenhuma alteração em runtime ou serviço.

Conclusão: validação efetiva da renderização Compose sintética concluída. Nenhum serviço foi iniciado; ainda não comprova a saúde real dentro do container SQL candidato (client ODBC no próprio container, CA confiável e login dedicado), isolamento e manifesto efetivo da VPS, recuperação independente de backup real, identidade/licenciamento, credenciais/Asaas externo, autorização humana ou operação financeira. **NO-GO produção permanece.**
