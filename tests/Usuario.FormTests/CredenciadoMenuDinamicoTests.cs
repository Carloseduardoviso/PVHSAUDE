using System.ComponentModel.DataAnnotations;
using System.Globalization;
using AutoMapper;
using AutoMapper.Extensions.ExpressionMapping;
using Infra.Data.Base;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.AutoMapper;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Infra.Data;
using PVHSAUDE.Web.Areas.Administracao.Controllers;
using Web.Models;

internal static class CredenciadoMenuDinamicoTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("FAIL: " + message);
            Console.WriteLine("PASS: Credenciamento menu - " + message);
        }

        var principal = new MenuCredenciamentoRespostaVm(Guid.NewGuid(), "Clínica", null, true, 1, [
            new MenuCredenciamentoRespostaVm(Guid.NewGuid(), "Especialidades", null, true, 1, [
                new MenuCredenciamentoRespostaVm(Guid.NewGuid(), "Cardiologia", null, true, 1),
                new MenuCredenciamentoRespostaVm(Guid.NewGuid(), "Oculto", null, false, 2)
            ])
        ]);
        var options = CredenciadoController.OpcoesMenus([principal]).ToList();
        Check(options.Count == 3 && options[0].Text == "Clínica" &&
            options[2].Text == "Clínica / Especialidades / Cardiologia",
            "menus e submenus de todos os niveis aparecem na lista");
        Check(options.All(x => x.Value == Guid.Parse(x.Value!).ToString()) &&
            options.All(x => x.Text != "Oculto"), "opcoes usam IDs do banco, sem menus inativos");

        static bool Valid(object model)
        {
            var ctx = new ValidationContext(model);
            return Validator.TryValidateObject(model, ctx, new List<ValidationResult>(), true);
        }
        var form = new Web.Models.CredenciadoVm {
            NomeFantasia = "Credenciado", RazaoSocial = "Razao", Cnpj = "12345678000190",
            MenuCredenciamentoId = principal.Id, DescontoId = Guid.NewGuid(),
            StatusCredenciamento = StatusCredenciamento.Ativo
        };
        Check(Valid(form), "formulario Web aceita menu selecionado sem Tipo legado");
        form.MenuCredenciamentoId = null;
        Check(!Valid(form), "formulario Web exige menu obrigatorio");
        form.MenuCredenciamentoId = Guid.Empty;
        Check(!Valid(form), "formulario Web rejeita menu vazio");
        form.MenuCredenciamentoId = principal.Id;

        var apiForm = new CredenciadoEntradaVm {
            RazaoSocial = form.RazaoSocial, NomeFantasia = form.NomeFantasia,
            Cnpj = form.Cnpj, DescontoId = form.DescontoId,
            MenuCredenciamentoId = principal.Id, StatusCredenciamento = StatusCredenciamento.Ativo
        };
        Check(Valid(apiForm), "API aceita entrada com MenuCredenciamentoId e sem Tipo");
        
        var database = "PVHSAUDE_MenuCredenciamentoTeste_" + Guid.NewGuid().ToString("N")[..8];
        var dbOptions = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(dbOptions, null!);
        try
        {
            await db.Database.MigrateAsync();
            var menuPai = new MenuCredenciamento("Menu criado em teste");
            var submenu = new MenuCredenciamento("Submenu de teste", menuPai.Id);
            var inativo = new MenuCredenciamento("Desativado");
            inativo.DefinirAtivo(false);
            var desconto = new Desconto("Desconto teste");
            db.AddRange(menuPai, submenu, inativo, desconto);
            await db.SaveChangesAsync();
            var mapper = new MapperConfiguration(c => {
                c.AddExpressionMapping(); c.AddProfile<AutoMapperConfig>();
            }, NullLoggerFactory.Instance).CreateMapper();
            var work = new UnitOfWork(db);
            var service = new CredenciadoService(
                new EntityRepository<Credenciado>(db), new EntityRepository<Plano>(db),
                new EntityRepository<CredenciadoEspecialidade>(db),
                new EntityRepository<CredenciadoProcedimento>(db),
                work, mapper, new FakeStorage(),
                new EntityRepository<CredenciadoImagem>(db),
                new EntityRepository<Beneficiario>(db),
                new EntityRepository<Desconto>(db),
                new EntityRepository<MenuCredenciamento>(db));
            apiForm.DescontoId = desconto.Id;
            apiForm.MenuCredenciamentoId = submenu.Id;
            var novo = await service.CriarAsync(apiForm, default);
            Check(novo.MenuCredenciamentoId == submenu.Id &&
                novo.Tipo == TipoCredenciado.MenuPersonalizado,
                "API cadastra credenciamento diretamente no submenu novo");
            db.ChangeTracker.Clear();
            var salvo = await service.ObterAsync(novo.Id, default);
            Check(salvo.MenuCredenciamentoId == submenu.Id &&
                salvo.MenuCredenciamentoNome == "Submenu de teste",
                "vinculo e nome do submenu persistem apos recarregar SQL");
            apiForm.MenuCredenciamentoId = menuPai.Id;
            await service.AtualizarAsync(novo.Id, apiForm, default);
            db.ChangeTracker.Clear();
            var editado = await service.ObterAsync(novo.Id, default);
            Check(editado.MenuCredenciamentoId == menuPai.Id &&
                editado.MenuCredenciamentoNome == menuPai.Nome,
                "API edita o vinculo para menu principal");

            async Task<bool> Rejeitado(Guid id)
            {
                apiForm.MenuCredenciamentoId = id;
                try { await service.AtualizarAsync(novo.Id, apiForm, default); return false; }
                catch (ServiceException) { return true; }
            }
            Check(await Rejeitado(inativo.Id), "API rejeita menu desativado");
            Check(await Rejeitado(Guid.NewGuid()), "API rejeita menu inexistente");
            Check(await Rejeitado(Guid.Parse("10000000-0000-0000-0000-000000000013")),
                "Empresa beneficiada nao e aceita no cadastro de credenciados");
            db.ChangeTracker.Clear();
            Check((await service.ObterAsync(novo.Id, default)).MenuCredenciamentoId == menuPai.Id,
                "Tentativas rejeitadas preservam vinculo anterior");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class FakeStorage : PVHSAUDE.Application.Interface.IImagemStorage
    {
        public Task<string> SalvarCredenciadoAsync(Guid id, string extensao, Stream conteudo, CancellationToken ct)
            => throw new NotSupportedException();
        public Task ExcluirCredenciadoAsync(string url, CancellationToken ct)
            => Task.CompletedTask;
    }
}
