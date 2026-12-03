using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Infra.Data.Base;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class HomologacaoIntegradaTests
{
    public static async Task Run()
    {
        const string cpf = "98765432109";
        const string senhaAntiga = "SenhaIntegradaPVH2026!";
        const string senhaNova = "NovaIntegradaPVH2026!";
        const string banco = "PVHSAUDE_Homologacao_0303_20261203";
        var options = new DbContextOptionsBuilder<Context>()
            .UseSqlServer($"Server=(localdb)\\MSSQLLocalDB;Database={banco};Integrated Security=True;TrustServerCertificate=True")
            .Options;
        using var client = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:15019") };
        var count = 0;
        void Check(bool valid, string description)
        {
            if (!valid) throw new Exception("FALHA: " + description);
            count++;
            Console.WriteLine("PASS: integrado - " + description);
        }
        var account = new PVHSAUDE.Infra.Auth.Account(
            new Infra.Auth.ProfileManager(new System.Security.Claims.ClaimsPrincipal()),
            new PVHSAUDE.Infra.Auth.Access(new Microsoft.AspNetCore.Http.HttpContextAccessor(), new HttpClient(),
                Microsoft.Extensions.Options.Options.Create(new PVHSAUDE.Infra.Helper.Settings.ApisSetting { SsaUrlApi = "http://127.0.0.1:15019" })));
        await using var db = new Context(options, account);
        if (await db.Set<Usuario>().AnyAsync() || await db.Beneficiarios.AnyAsync())
            throw new Exception("Banco isolado nao esta vazio. Teste nao executado.");
        var plano = new Plano("Plano Homologacao", "Somente testes", 79.90m,
            Periodicidade.Mensal, null);
        var beneficiario = new Beneficiario("Titular Ficticio", cpf, new DateTime(1995, 1, 1),
            plano.Id, new DateTime(2026, 1, 1), new DateTime(2030, 1, 1));
        beneficiario.DefinirCodigo("TST012026");
        beneficiario.DefinirStatus(StatusBeneficiario.Ativo);
        var usuario = new Usuario
        {
            NomeCompleto = beneficiario.Nome,
            Email = "ficticio@example.test", EmailNormalizado = "FICTICIO@EXAMPLE.TEST",
            Role = Role.Beneficiario, Ativo = true, CpfSolicitado = cpf,
            BeneficiarioId = beneficiario.Id
        };
        usuario.SenhaHash = new PasswordHasher<Usuario>().HashPassword(usuario, senhaAntiga);
        db.Planos.Add(plano);
        db.Beneficiarios.Add(beneficiario);
        db.Set<Usuario>().Add(usuario);
        await db.SaveChangesAsync();
        async Task<HttpResponseMessage> Get(string path, string? token = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (token is not null) request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            return await client.SendAsync(request);
        }
        async Task<HttpResponseMessage> Post(string path, object body, string? token = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            { Content = JsonContent.Create(body) };
            if (token is not null) request.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            return await client.SendAsync(request);
        }
        using (var health = await Get("/health"))
            Check(health.StatusCode == HttpStatusCode.OK, "API responde 200");
        using (var anonymous = await Get("/api/acesso-beneficiario/me"))
            Check(anonymous.StatusCode == HttpStatusCode.Unauthorized, "anonimo recebe 401");
        using (var wrong = await Post("/Auth/beneficiario", new { cpf, senha = "Incorreta" }))
            Check(wrong.StatusCode == HttpStatusCode.Unauthorized, "senha incorreta rejeitada");
        string token;
        using (var login = await Post("/Auth/beneficiario", new { cpf, senha = senhaAntiga }))
        {
            Check(login.StatusCode == HttpStatusCode.OK, "login real retorna 200");
            using var json = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            token = json.RootElement.GetProperty("token").GetString()!;
            Check(!string.IsNullOrWhiteSpace(token), "token JWT recebido");
        }
        using (var me = await Get("/api/acesso-beneficiario/me", token))
            Check(me.StatusCode == HttpStatusCode.OK, "JWT acessa area privada");
        using (var admin = await Get("/api/acesso-beneficiario/contas", token))
            Check(admin.StatusCode == HttpStatusCode.Unauthorized, "beneficiario nao acessa admin");
        using (var change = await Post("/api/acesso-beneficiario/senha/alterar",
            new { senhaAtual = senhaAntiga, novaSenha = senhaNova }, token))
            Check(change.StatusCode == HttpStatusCode.NoContent, "senha alterada por endpoint autenticado");
        using (var revoked = await Get("/api/acesso-beneficiario/me", token))
            Check(revoked.StatusCode == HttpStatusCode.Unauthorized, "JWT anterior revogado");
        using (var old = await Post("/Auth/beneficiario", new { cpf, senha = senhaAntiga }))
            Check(old.StatusCode == HttpStatusCode.Unauthorized, "senha antiga rejeitada");
        using (var updated = await Post("/Auth/beneficiario", new { cpf, senha = senhaNova }))
        {
            Check(updated.StatusCode == HttpStatusCode.OK, "nova senha permite login");
            using var json = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
            using var me = await Get("/api/acesso-beneficiario/me", json.RootElement.GetProperty("token").GetString());
            Check(me.StatusCode == HttpStatusCode.OK, "novo JWT acessa area privada");
        }
        Console.WriteLine($"HOMOLOGACAO_INTEGRADA_OK: {count} verificacoes.");
        Console.WriteLine("Execute --revogacao-sessoes separadamente, apos a janela do limitador de login.");
    }
}
