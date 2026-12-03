using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class RevogacaoSessoesTests
{
    public static async Task Run()
    {
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            @"Server=(localdb)\MSSQLLocalDB;Database=PVHSAUDE_Homologacao_0303_20261203;Integrated Security=True;TrustServerCertificate=True").Options;
        await using var db = new Context(options, null!);
        var titular = await db.Set<Usuario>().SingleAsync(x => x.Email == "ficticio@example.test" && x.Role == Role.Beneficiario);
        var identificadorAdmin = Guid.NewGuid().ToString("N");
        var emailAdmin = $"admin-{identificadorAdmin}@example.test";
        var admin = new Usuario { NomeCompleto = "Administrador Ficticio", Email = emailAdmin,
            EmailNormalizado = emailAdmin.ToUpperInvariant(), Role = Role.Administrador, Ativo = true };
        var senha = Guid.NewGuid().ToString("N") + "!";
        admin.SenhaHash = new PasswordHasher<Usuario>().HashPassword(admin, senha);
        db.Set<Usuario>().Add(admin);
        await db.SaveChangesAsync();
        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:15019") };
        int count = 0;
        void Check(bool ok, string label) { if (!ok) throw new Exception(label); count++; Console.WriteLine("PASS: " + label); }
        async Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body = null, string? token = null)
        {
            using var req = new HttpRequestMessage(method, path);
            if (body != null) req.Content = JsonContent.Create(body);
            if (token != null) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(req);
        }
        async Task<string> Login(string path, object body)
        {
            using var response = await Send(HttpMethod.Post, path, body);
            Check(response.StatusCode == HttpStatusCode.OK, "Login autenticado: " + path);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("token").GetString()!;
        }
        async Task VerifyAccess(string path, string token, HttpStatusCode expected, string description)
        {
            using var response = await Send(HttpMethod.Get, path, token: token);
            Check(response.StatusCode == expected, description);
        }
        var adminToken = await Login("/Auth/login", new { email = admin.Email, senha });
        if (!titular.Ativo)
        {
            using var restored = await Send(HttpMethod.Post,
                "/api/acesso-beneficiario/contas/" + titular.Id + "/reativar", token: adminToken);
            if (restored.StatusCode != HttpStatusCode.NoContent)
                throw new Exception($"Preparacao da conta ficticia falhou: HTTP {(int)restored.StatusCode}");
            Console.WriteLine("PREPARACAO: conta ficticia reativada pelo fluxo administrativo.");
        }
        var beneficiaryToken = await Login("/Auth/beneficiario",
            new { cpf = titular.CpfSolicitado, senha = "NovaIntegradaPVH2026!" });
        await VerifyAccess("/api/acesso-beneficiario/me", beneficiaryToken,
            HttpStatusCode.OK, "Beneficiario inicialmente autorizado");
        var basePath = "/api/acesso-beneficiario/contas/" + titular.Id;
        using (var forbidden = await Send(HttpMethod.Post, basePath + "/bloquear", token: beneficiaryToken))
            Check(forbidden.StatusCode == HttpStatusCode.Unauthorized, "Beneficiario nao pode bloquear contas");
        using (var blocked = await Send(HttpMethod.Post, basePath + "/bloquear", token: adminToken))
            Check(blocked.StatusCode == HttpStatusCode.NoContent, "Administrador bloqueia a conta");
        await VerifyAccess("/api/acesso-beneficiario/me", beneficiaryToken,
            HttpStatusCode.Unauthorized, "JWT revogado apos bloqueio");
        using (var denied = await Send(HttpMethod.Post, "/Auth/beneficiario",
            new { cpf = titular.CpfSolicitado, senha = "NovaIntegradaPVH2026!" }))
            Check(denied.StatusCode == HttpStatusCode.Unauthorized, $"Login negado durante bloqueio (HTTP {(int)denied.StatusCode})");
        using (var reactivated = await Send(HttpMethod.Post, basePath + "/reativar", token: adminToken))
            Check(reactivated.StatusCode == HttpStatusCode.NoContent, "Administrador reativa a conta");
        await VerifyAccess("/api/acesso-beneficiario/me", beneficiaryToken,
            HttpStatusCode.Unauthorized, "JWT anterior continua revogado");
        var freshToken = await Login("/Auth/beneficiario",
            new { cpf = titular.CpfSolicitado, senha = "NovaIntegradaPVH2026!" });
        await VerifyAccess("/api/acesso-beneficiario/me", freshToken,
            HttpStatusCode.OK, "Nova sessao liberada apos reativacao");
        Console.WriteLine($"REVOGACAO_OK: {count} verificacoes.");
    }
}
