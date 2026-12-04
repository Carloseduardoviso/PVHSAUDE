using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Enuns;

internal static class CredenciadoPrivacidadeTests
{
    public static async Task Run()
    {
        var ativo = new CredenciadoRespostaVm(Guid.NewGuid(), "Empresa", "Empresa", "12345678000190", null, null, null, null, null, null, null, "Interno", TipoCredenciado.EsteticaBeleza, StatusCredenciamento.Ativo, null, [], [], null, DateTime.UtcNow);
        var inativo = ativo with { Id = Guid.NewGuid(), StatusCredenciamento = StatusCredenciamento.Suspenso };
        var controller = new CredenciadosController(new Fake([ativo, inativo])) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        foreach (var claims in new Claim[][] { [], [new(ClaimTypes.Role, "Administrador")], [new(ClaimTypes.Role, "Beneficiario"), new(AcessoMenu.Claim, "Credenciado")], [new(ClaimTypes.Role, "Administrador"), new(AcessoMenu.Claim, "Credenciado")] })
        {
            controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, claims.Length == 0 ? null : "Teste"));
            var autorizado = claims.Any(x => x.Type == ClaimTypes.Role && x.Value == "Administrador") && claims.Any(x => x.Type == AcessoMenu.Claim);
            var lista = (List<CredenciadoRespostaVm>)((OkObjectResult)await controller.Listar(default)).Value!;
            Check(lista.Count == (autorizado ? 2 : 1) && lista.All(x => autorizado ? x.Observacoes == "Interno" : x.Observacoes is null), "lista respeita privacidade");
            var detalhe = (CredenciadoRespostaVm)((OkObjectResult)await controller.Obter(ativo.Id, default)).Value!;
            Check(autorizado ? detalhe.Observacoes == "Interno" : detalhe.Observacoes is null, "detalhe respeita privacidade");
            Check(autorizado ? await controller.Obter(inativo.Id, default) is OkObjectResult : await controller.Obter(inativo.Id, default) is NotFoundResult, "inativo protegido");
        }
    }
    private static void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); Console.WriteLine("PASS: Credenciado privacidade - " + msg); }
    private sealed class Fake(List<CredenciadoRespostaVm> itens) : ICredenciadoService
    {
        public Task<List<CredenciadoRespostaVm>> ListarAsync(CancellationToken ct) => Task.FromResult(itens);
        public Task<CredenciadoRespostaVm> ObterAsync(Guid id, CancellationToken ct) => Task.FromResult(itens.Single(x => x.Id == id));
        public Task<CredenciadoRespostaVm> CriarAsync(CredenciadoEntradaVm vm, CancellationToken ct) => throw new NotSupportedException();
        public Task AtualizarAsync(Guid id, CredenciadoEntradaVm vm, CancellationToken ct) => throw new NotSupportedException();
        public Task ExcluirAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> UploadImagemAsync(Guid id, string nome, long tamanho, Stream conteudo, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoverImagemAsync(Guid id, string url, CancellationToken ct) => throw new NotSupportedException();
    }
}
