# PVH - healthcheck SQL por TLS V4 aprovado em ambiente sintetico (27/12/2026)

**APROVADO no ensaio sintetico; homologacao operacional e Asaas real NO-GO.** Complementa V2Actual, V3Actual e V4Preflight preservados. Sem VPS, producao, dados reais, pagamento, Asaas, EF, backup, download ou rede externa.

## Escopo e reproducibilidade

Commit base e worktree detached limpo: d0b09c81d7586d80a24672a5d03a905223bffcef.
Runner scripts/Invoke-PvhSqlHealthTrustFixture.V4.ps1 SHA256 CA93BE1DD640C250DA210130B7FA58F6BEE64DFB30902762A082753A90D58E1D.
Module LoginDiagnosticV4 SHA256 B60858968708A9979617ADBFA9B0CCFBD7B9FF7A0A8B9A9EA75BA40CE8606A40; teste 6750D4191E7FC5F5CF407BC1D51A4D26AE69F7AFEC7CA87FBAC29B6863CB5B93.
Module RuntimeMetadataV3 98466887FBD3D9CC06B0F65F72E25FEE0AEE118814E0B3500FF0F9BCE70F5574; teste 3AAACDB68A8501C9FC8E5A7A03FA2755CDBFCEDAEFD350234D786EB3DEC3407C.
Guards originais EDC3FA07555915260D417E6D9CCD17D6501885B12DEA535E54F1FCEF7815A2A5; teste F95D20CF18405E8903782CE456436A3894D1287762C5665F4DBD83269E187241.
Helper fonte EfRuntimeIdentityV2 15C60EAF32414883A4CE6ABF826B47D0B08F1546AFBADF05AAC16FF7BB9BD62B; BackupRestore guard 04562A4FF1EA22D202ADD84A7FF2C5A3174DA47A1AB3216CF558BFC50B53A429; Dockerfile inerte de CA publica F90E1692F085974BAC07B80325740705A22C6B7B06FD7ACC0087AACE6EB46788.

Os 149 testes puros previamente aprovados (45 V4, 60 originais, 44 V3) mantem os mesmos arquivos/pins; nao repetidos aqui. O V4 corrigiu incongruencia do verificador anterior de marcadores, preservou as sete verificacoes de privilegios, separou CREATE/ROLE e manteve TLS/identidade/guardas/cleanup. A tentativa V4 anterior documentada ocorreu com launcher PowerShell filho e falhou por ACTION_PRESENT, exit2/5 s, sem efeitos, rechecagem natural somente leitura PASS. Outra janela distinta V4: ACTION_PRESENT antes de efeitos, exit2/8 s, cleanup true, residual 0/0/0/0/0, todas as flags de teste falsas, rechecagem natural PASS exit0, sem repeticao naquela janela.

Nesta janela distinta autorizada, invocacao direta PowerShell 7 (mesmo processo, sem PowerShell filho), com pin check do worktree/runner e do BackupRestore guard, depois cmdlet de invocacao de script:

    & $f -RunSynthetic -AcceptSqlDeveloperFixtureLicense

O launcher validou previamente PowerShell >=7.2, commit limpo e hashes acima; o runner valida hashes internos antes de executar. Guarda original manteve a exclusao exclusiva de seu PID, CPU<80%, RAM>=8GiB, disco>=10GB, ACTION=0 e workers estaveis, tres amostras com intervalo 8s. Nenhuma filtragem nova, processo encerrado, obfuscacao, mudanca de runner, relaxamento de guarda ou retry. A execucao direta elimina uma camada de launcher desnecessaria. O sucesso **nao comprova a causa** dos bloqueios anteriores; nenhum commandline/processo concorrente foi inspecionado para atribuir a causa.

## Resultado concreto: PASS

Terminal redigido, exit0, 271 s:

    State=SYNTHETIC_SQL_HEALTH_TRUST_PASSED
    Stage=COMPLETE; FailureCode=NONE
    OriginalImageIdentity=true; TrustedImageIdentity=true; SqlIdentityVerified=true
    PrepUidSecretVerified=true; BaseUidSecretVerified=true
    CandidateUidSecretVerified=true; UidSecretVerified=true
    UnknownCaRejected=true; WrongSanRejected=true
    RealHealthVerified=true; HealthStatus=healthy
    BaseImage=sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f
    TrustedImage=sha256:f3e7155d1ed8eaa4282220f895c52875e48a77c3f7e2798addf7341c5e4b90c8
    CaSha256=266C6536A8129F0AE04576E8F8C0ECAD9A2048A428AB23479E5B81C404008020
    BindingSha256=943CADA98F0A5ED71672CA56E8378792EBF4E8A61D849C4B5D52A0729DBBB687
    Uid=10001; Gid=10001
    CleanupConfirmed=true
    ResidualBefore=0/0/0/0/0; ResidualAfter=0/0/0/0/0
    OperationalHomologation=false; CanOperate=false

A fixture SQL Server 2022 Developer isolada e temporaria validou o usuario mssql, entrypoint e cmd originais, adicao da CA publica a imagem derivada, identidade do servidor SQL pelos endpoints exatos e ODBC TLS estrito, segredo ficticio legivel exclusivamente pelo usuario/grupo esperados e modo600 verificado, login dedicado ficticio com as sete verificacoes de menor privilegio antes/depois da reinicializacao, rejeicao de CA nao confiavel no container base e rejeicao do SAN errado no candidato. O healthcheck real do Docker dentro do container candidato atingiu healthy e o comando SQL estrito real passou. Apenas recursos proprios identificados foram limpos, cinco categorias de residuos zeradas antes/depois. Sem alegacao de preservacao integral de cada CA original ou de comportamento do servidor VPS.

## Decisao

Lacuna tecnicamente comprovada: healthcheck SQL intra-container com trust de CA e identidade TLS estritos; nao repetir este ensaio, EF/backup ou config Compose ja comprovados. Producao requer, separadamente, acesso SSH/SFTP autorizado e identidade verificada, backup criptografado independente/restauracao validada, auditoria do manifesto/config efetivo da VPS, credenciais Production segregadas e ativacao/homologacao controladas. Nenhuma destas acoes foi feita nesta janela; nao habilitar Asaas real nem alterar operacao. Slot liberado ao RAC36.
