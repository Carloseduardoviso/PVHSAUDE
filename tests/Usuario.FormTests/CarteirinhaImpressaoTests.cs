using PVHSAUDE.Web.Areas.Beneficiario.Controllers;

internal static class CarteirinhaImpressaoTests
{
    public static void Run()
    {
        var raiz = FindRoot();
        var view = File.ReadAllText(Path.Combine(raiz, "src", "Web", "Areas", "Beneficiario", "Views", "MinhaArea", "Carteirinha.cshtml"));
        var css = File.ReadAllText(Path.Combine(raiz, "src", "Web", "wwwroot", "css", "area-beneficiario.css"));
        var js = File.ReadAllText(Path.Combine(raiz, "src", "Web", "wwwroot", "js", "carteirinha-impressao.js"));

        Check(view.Contains("id=\"imprimir-carteirinha\""), "Botao de impressao presente");
        Check(view.Contains("id=\"baixar-carteirinha-pdf\""), "Acao de salvar PDF presente");
        Check(view.Contains("@Model.Nome") && view.Contains("@Model.Codigo") && view.Contains("@Model.PlanoNome") && view.Contains("@Model.DataValidade"), "Documento apresenta dados principais");
        Check(view.Contains("carteirinha-print-note") && view.Contains("Não comprova elegibilidade atual"), "Documento impresso alerta sobre elegibilidade");
        Check(view.Contains("carteirinha-print-page") && view.Contains("beneficiario-digital-card"), "Pagina identifica o cartao para impressao");
        Check(view.Contains("carteirinha-empresarial") && view.Contains("carteirinha-fisica") && view.Contains("Model.TipoPessoa"), "Carteirinha seleciona modelo conforme tipo de pessoa");
        Check(view.Contains("Model.EmpresaImagemUrl") && view.Contains("EMPRESARIAL"), "Modelo empresarial usa imagem cadastrada da empresa");
        Check(view.Contains("carteirinha-verso") && view.Contains("Nº DO CARTÃO / INSCRIÇÃO"), "Frente e verso usam numero de inscricao");
        Check(css.Contains("@media print") && css.Contains("@page") && css.Contains("150mm"), "Layout de impressao e pagina A4 configurados");
        Check(css.Contains("max-width: 380px") && css.Contains("max-width: 520px") && css.Contains("max-width: 767.98px"), "Breakpoints responsivos configurados");
        Check(css.Contains(".carteirinha-print-page > :not(.beneficiario-digital-card):not(.carteirinha-verso):not(.carteirinha-print-note)"), "Frente e verso preservados na impressao");
        Check(js.Contains("window.print()") && js.Contains("imprimir-carteirinha") && js.Contains("baixar-carteirinha-pdf"), "Botoes acionam impressao do navegador");
        Check(typeof(MinhaAreaController).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true).Length == 1, "Pagina continua protegida por autenticacao");
    }

    private static string FindRoot()
    {
        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current != null && (!Directory.Exists(Path.Combine(current.FullName, "src", "Web")) || !Directory.Exists(Path.Combine(current.FullName, "tests", "Usuario.FormTests"))))
            current = current.Parent;
        if (current == null) throw new DirectoryNotFoundException("Raiz do projeto PVHSAUDE nao encontrada.");
        return current.FullName;
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
}
