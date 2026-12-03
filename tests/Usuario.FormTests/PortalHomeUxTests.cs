internal static class PortalHomeUxTests
{
    public static void Run()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Web"));
        var layout = File.ReadAllText(Path.Combine(root, "Views", "Shared", "_Layout.cshtml"));
        var credenciadas = File.ReadAllText(Path.Combine(root, "Views", "Home", "Credenciadas.cshtml"));
        var credenciadoForm = File.ReadAllText(Path.Combine(root, "Areas", "Administracao", "Views", "Credenciado", "_Form.cshtml"));
        var homeController = File.ReadAllText(Path.Combine(root, "Controllers", "HomeController.cs"));
        var clinicasIndex = layout.IndexOf("asp-action=\"ClinicasPopulares\"", StringComparison.Ordinal);
        var esteticaIndex = layout.IndexOf("asp-action=\"EsteticaBeleza\"", StringComparison.Ordinal);
        var esporteIndex = layout.IndexOf("id=\"esporte-parceiros-menu\"", StringComparison.Ordinal);
        Check(clinicasIndex >= 0 && esteticaIndex > clinicasIndex && esporteIndex > esteticaIndex,
            "menu Estética & Beleza aparece imediatamente após Clínicas Populares e antes de Esporte Parceiros");
        Check(layout.Contains("Estética &amp; Beleza") && layout.Contains("M12 3c1.4 2.8"),
            "menu Estética & Beleza exibe rótulo e ícone de brilho");
        Check(homeController.Contains("EsteticaBeleza(CancellationToken ct)") &&
            homeController.Contains("MenuCredenciado(TipoCredenciado.EsteticaBeleza"),
            "rota pública Estética & Beleza filtra pelo tipo correto");
        Check(homeController.Contains("model.Empresas = model.Empresas.Where(x => x.Tipo == tipo).ToList()"),
            "páginas de categorias exibem somente credenciados do tipo selecionado");
        Check(credenciadas.Contains("foreach (var empresa in Model.Empresas)") &&
            credenciadas.Contains("_EmpresaCard"),
            "listagem Estética & Beleza reutiliza cartões padronizados de credenciados");
        Check(credenciadoForm.Contains("GetEnumSelectList<PVHSAUDE.Domain.Enuns.TipoCredenciado>()") &&
            credenciadoForm.Contains("asp-for=\"Tipo\""),
            "cadastro e edição administrativa geram opções a partir do enum de categorias");
        Check(!credenciadoForm.Contains("EsteticaBeleza"),
            "formulário administrativo não mantém lista manual desatualizável de categorias");
        var enumPath = Path.GetFullPath(Path.Combine(root, "..", "Domain", "Enuns", "TipoCredenciado.cs"));
        var enumSource = File.ReadAllText(enumPath);
        var categoryActions = new[]
        {
            ("ClinicaTerapeutica", "TipoCredenciado.Clinica"),
            ("ClinicaTerapeuticaCredenciada", "TipoCredenciado.ClinicaTerapeuticaCredenciada"),
            ("ClinicaMedicaTerapeutica", "TipoCredenciado.Laboratorio"),
            ("LaboratorioExames", "TipoCredenciado.Hospital"),
            ("ExamesImagens", "TipoCredenciado.CentroDiagnostico"),
            ("Odontologia", "TipoCredenciado.Farmacia"),
            ("ClinicasPopulares", "TipoCredenciado.ClinicasPopulares"),
            ("EsteticaBeleza", "TipoCredenciado.EsteticaBeleza"),
            ("Academia", "TipoCredenciado.Academia"),
            ("Futebol", "TipoCredenciado.Futebol"),
            ("Natacao", "TipoCredenciado.Natacao"),
            ("Otica", "TipoCredenciado.Otica"),
            ("RoupaEsportiva", "TipoCredenciado.RoupaEsportiva")
        };
        foreach (var (action, tipo) in categoryActions)
            Check(homeController.Contains($" {action}(CancellationToken ct)") &&
                homeController.Contains($"MenuCredenciado({tipo}"),
                $"rota {action} filtra exclusivamente {tipo}");
        Check(enumSource.Contains("EsteticaBeleza = 14") &&
            enumSource.Contains("ClinicasPopulares = 6") &&
            enumSource.Contains("Academia = 7") &&
            enumSource.Contains("EmpresaBeneficiada = 13"),
            "novo tipo Estética & Beleza preserva os identificadores numéricos legados");
        Check(credenciadoForm.Contains("x.Value != ((int)PVHSAUDE.Domain.Enuns.TipoCredenciado.EmpresaBeneficiada).ToString()"),
            "categoria interna Empresa Beneficiada permanece fora do cadastro de estabelecimentos públicos");
        Check(layout.IndexOf("asp-action=\"EsteticaBeleza\"", StringComparison.Ordinal) <
            layout.IndexOf("id=\"esporte-parceiros-menu\"", StringComparison.Ordinal) &&
            layout.Contains("asp-action=\"ClinicaTerapeutica\"") &&
            layout.Contains("asp-action=\"ClinicaMedicaTerapeutica\"") &&
            layout.Contains("asp-action=\"LaboratorioExames\"") &&
            layout.Contains("asp-action=\"ExamesImagens\"") &&
            layout.Contains("asp-action=\"Odontologia\""),
            "menu público mantém todas as categorias de saúde e beleza antes das seções esportivas");
        var empresaCard = File.ReadAllText(Path.Combine(root, "Views", "Home", "_EmpresaCard.cshtml"));
        Check(empresaCard.Contains("href=\"tel:@telefoneDigits\"") &&
            empresaCard.Contains("https://wa.me/@whatsappDigits") &&
            empresaCard.Contains("rel=\"noopener noreferrer\""),
            "cartões oferecem ligação e WhatsApp com links seguros e números normalizados");
        Check(empresaCard.Contains("telefoneDigits.Length >= 10") &&
            empresaCard.Contains("whatsappDigits.Length >= 12"),
            "ações de contato só aparecem quando há número válido");
        Check(empresaCard.Contains("empresa.ImagemUrls") &&
            empresaCard.Contains("object-fit") == false,
            "cartões mantêm a galeria e o conteúdo original das imagens");
        var consultaController = File.ReadAllText(Path.Combine(root, "Areas", "Administracao", "Controllers", "ConsultarCarteirinhaController.cs"));
        var consultaView = File.ReadAllText(Path.Combine(root, "Areas", "Administracao", "Views", "ConsultarCarteirinha", "Index.cshtml"));
        var menusAdmin = File.ReadAllText(Path.Combine(root, "..", "Domain", "Enuns", "MenusAdministrativos.cs"));
        var adminLayout = File.ReadAllText(Path.Combine(root, "Areas", "Administracao", "Views", "Shared", "_Layout.cshtml"));
        Check(menusAdmin.Contains("[\"ConsultarCarteirinha\"] = \"Consultar carteirinha\"") &&
            adminLayout.Contains("MenusAdministrativos.Opcoes") && adminLayout.Contains("AcessoMenu.PodeAcessar"),
            "consulta de carteirinha entra no menu administrativo respeitando permissões por usuário");
        Check(consultaController.Contains("AcessoFinanceiro.PodeExecutar") &&
            consultaController.Contains("OperacaoFinanceira.ConsultarRelatorios") &&
            consultaController.Contains("financeiro.InadimplentesAsync"),
            "consulta exige permissão de relatório e verifica inadimplência financeira real");
        Check(consultaController.Contains("Dependentes.Select") &&
            consultaController.Contains("vigência futura") &&
            consultaController.Contains("validade vencida") &&
            consultaView.Contains("Dependentes vinculados"),
            "consulta apresenta titular e dependentes com vigência e inadimplência");
        Check(consultaController.Contains("codigo.Length > 32") &&
            consultaController.Contains("StringComparison.OrdinalIgnoreCase") &&
            consultaView.Contains("method=\"get\""),
            "consulta valida e limita número da carteirinha sem aceitar entrada excessiva");
        var beneficiariosApi = File.ReadAllText(Path.Combine(root, "..", "Api", "Controllers", "BeneficiariosController.cs"));
        var beneficiarioMvc = File.ReadAllText(Path.Combine(root, "Areas", "Administracao", "Controllers", "BeneficiarioController.cs"));
        var beneficiarioService = File.ReadAllText(Path.Combine(root, "..", "Application", "AppService", "BeneficiarioService.cs"));
        Check(beneficiariosApi.Contains("AcessoMenu.PodeAcessar(User, \"Beneficiario\")") &&
            beneficiariosApi.Contains("PodeGerenciar()") && beneficiariosApi.Contains("PodeExcluir()"),
            "API de beneficiários valida menu e separa consulta, gerenciamento e exclusão por perfil");
        Check(beneficiarioMvc.Contains("[Authorize(Roles = \"Administrador,Gestor\")]") &&
            beneficiarioMvc.Contains("ValidateAntiForgeryToken"),
            "telas de cadastro, edição e inativação restringem alterações a gestor e administrador com antiforgery");
        Check(beneficiarioService.Contains("ValidarDependentes(null") &&
            beneficiarioService.Contains("ValidarDependentes(id") &&
            beneficiarioService.Contains("cpfs.Distinct(StringComparer.Ordinal)") &&
            beneficiarioService.Contains("Este CPF já está vinculado a outro dependente"),
            "serviço impede CPF repetido entre titular e dependentes ou entre cadastros");
        Check(beneficiarioService.Contains("lista.Count > 5") &&
            beneficiarioService.Contains("Enum.IsDefined(vm.Status)") &&
            File.ReadAllText(Path.Combine(root, "..", "Application", "ViewModels", "BeneficiarioEntradaVm.cs")).Contains("[Required, DataNascimento"),
            "cadastro valida limite de dependentes, enum de situação e data de nascimento do titular");
        var apiRoot = Path.Combine(root, "..", "Api");
        var authConfig = File.ReadAllText(Path.Combine(apiRoot, "Configs", "AuthServiceConfig.cs"));
        var authController = File.ReadAllText(Path.Combine(apiRoot, "Controllers", "AuthController.cs"));
        var jwtService = File.ReadAllText(Path.Combine(root, "..", "Application", "AppService", "AppJwtService.cs"));
        var authService = File.ReadAllText(Path.Combine(root, "..", "Application", "AppService", "AuthService.cs"));
        var usuarioService = File.ReadAllText(Path.Combine(root, "..", "Application", "AppService", "UsuarioService.cs"));
        var usuarioController = File.ReadAllText(Path.Combine(root, "Areas", "Administracao", "Controllers", "UsuarioController.cs"));
        var contaController = File.ReadAllText(Path.Combine(root, "Controllers", "ContaController.cs"));
        var webProgram = File.ReadAllText(Path.Combine(root, "Program.cs"));
        var cookieEvents = File.ReadAllText(Path.Combine(root, "Services", "UsuarioCookieEvents.cs"));
        var apiProgram = File.ReadAllText(Path.Combine(apiRoot, "Program.cs"));
        Check(authConfig.Contains("OnTokenValidated") && authConfig.Contains("!usuario.Ativo") &&
            authConfig.Contains("credencial_versao") && authConfig.Contains("usuario.Role.ToString()"),
            "JWT revalida conta ativa, perfil e versão da credencial no banco a cada autenticação");
        Check(authConfig.Contains("AcessoMenu.Atualizar(identity, usuario.Menus)") &&
            authConfig.Contains("action.ActionName is not (") &&
            authConfig.Contains("context.Fail("),
            "JWT atualiza menus e restringe tokens de beneficiário às rotas próprias");
        Check(jwtService.Contains("DateTime.UtcNow.AddHours(6)") &&
            jwtService.Contains("ValidateIssuer = true") && jwtService.Contains("ValidateAudience = true") &&
            jwtService.Contains("ValidateIssuerSigningKey = true") &&
            jwtService.Contains("SecurityAlgorithms.HmacSha256Signature"),
            "JWT usa validade definida, emissor, audiência e assinatura HMAC validada");
        Check(authController.Contains("EnableRateLimiting(\"login\")") &&
            apiProgram.Contains("PermitLimit = 10") &&
            apiProgram.Contains("Window = TimeSpan.FromMinutes(1)"),
            "login possui limitação de tentativas por IP");
        Check(authService.Contains("DummyHash") && authService.Contains("!entity.Ativo") &&
            authService.Contains("PasswordVerificationResult.Failed"),
            "login usa hash fictício para usuário inexistente e rejeita contas inativas ou senhas incorretas");
        Check(webProgram.Contains("options.Cookie.HttpOnly = true") &&
            webProgram.Contains("options.Cookie.SecurePolicy = CookieSecurePolicy.Always") &&
            webProgram.Contains("options.SlidingExpiration = false") &&
            webProgram.Contains("options.ExpireTimeSpan = TimeSpan.FromHours(6)"),
            "cookies administrativos e de beneficiário são HttpOnly, Secure e expiram em seis horas");
        Check(cookieEvents.Contains("ValidatePrincipal") && cookieEvents.Contains("context.RejectPrincipal()") &&
            cookieEvents.Contains("Auth/sessao"),
            "sessão web revalida o JWT na API e encerra o cookie quando a validação falha");
        Check(contaController.Contains("ValidateAntiForgeryToken") &&
            contaController.Contains("Url.IsLocalUrl(returnUrl)") &&
            contaController.Contains("LocalRedirect"),
            "login protege POST contra CSRF e impede redirecionamento para endereço externo");
        Check(usuarioController.Contains("Authorize(Roles = \"Administrador\")") &&
            usuarioController.Contains("ValidateAntiForgeryToken") &&
            usuarioController.Contains("Inativar") && usuarioController.Contains("Ativar"),
            "gestão de usuários é exclusiva do administrador e protege operações POST");
        Check(usuarioService.Contains("Role.Administrador") &&
            usuarioService.Contains("!await repository.ExisteAsync(x => x.Id != id && x.Ativo && x.Role == Role.Administrador, ct)") &&
            usuarioService.Contains("VersaoCredencial = Guid.NewGuid()") &&
            usuarioService.Contains("HashPassword"),
            "gestão preserva último administrador e revoga sessões ao trocar senha, perfil ou situação");
        var css = File.ReadAllText(Path.Combine(root, "wwwroot", "css", "site.css"));
        Check(css.Contains(".rede-lista .rede-acoes") &&
            css.Contains("grid-template-columns: repeat(2, minmax(0, 1fr))") &&
            css.Contains("min-height: 44px"),
            "contatos têm botões acessíveis e grade responsiva em celulares");
        var script = File.ReadAllText(Path.Combine(root, "wwwroot", "js", "portal-carousel.js"));
        var bannerScript = File.ReadAllText(Path.Combine(root, "wwwroot", "js", "banner-form.js"));
        var bannersView = File.ReadAllText(Path.Combine(root, "Views", "Home", "_Banners.cshtml"));
        var sobreNos = File.ReadAllText(Path.Combine(root, "Views", "Home", "SobreNos.cshtml"));

        Check(css.Contains(".portal-banner-layout .banner-lateral-esquerda .banner-imagem") && css.Contains("height: 100%; object-fit: contain;"), "banners laterais preservam a arte sem corte");
        Check(css.Contains(".banner-central { order: -1;"), "banner central tem prioridade em telas menores");
        Check(script.Contains("interval: 8000"), "carrossel aguarda oito segundos antes de trocar");
        Check(bannerScript.Contains("Uso recomendado:"), "cadastro explica a função de cada posição");
        Check(bannersView.Contains("h6 visually-hidden banner-titulo"), "títulos técnicos ficam ocultos visualmente no portal");
        Check(sobreNos.Contains("sobre-nos-hero") && sobreNos.Contains("sobre-nos-cuidado-familiar.png"), "sobre nós apresenta hero com imagem institucional");
        Check(sobreNos.Contains("Nossa história") && sobreNos.Contains("Grupo Kaheli"), "sobre nós explica a origem da rede");
        Check(sobreNos.Contains("Terapias essenciais") && sobreNos.Contains("Saúde em rede") && sobreNos.Contains("Economia no dia a dia"), "sobre nós apresenta os benefícios principais");
        Check(sobreNos.Contains("descontos de até 40%") && sobreNos.Contains("Sua saúde começa aqui."), "sobre nós apresenta economia e chamada final");
        Check(css.Contains(".sobre-nos-hero { display: grid;") && css.Contains("grid-template-columns: minmax(0, 1fr) minmax(320px, .9fr);"), "sobre nós organiza hero em duas colunas");
        Check(css.Contains(".sobre-nos-hero img") && css.Contains("object-fit: cover;"), "sobre nós enquadra a imagem institucional");
        Check(css.Contains("@media (max-width: 767.98px) { .sobre-nos-hero { grid-template-columns: 1fr;"), "sobre nós empilha hero no celular");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Portal UX: " + message);
        Console.WriteLine("PASS: Portal UX - " + message);
    }
}
