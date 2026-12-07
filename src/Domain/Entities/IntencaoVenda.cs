using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Domain.Entities;

public class IntencaoVenda
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Nome { get; private set; } = "";
    public string Email { get; private set; } = "";
    public string Telefone { get; private set; } = "";
    public string Cpf { get; private set; } = "";
    public DateTime? DataNascimento { get; private set; }
    public Guid PlanoId { get; private set; }
    public string PlanoNome { get; private set; } = "";
    public decimal ValorPlano { get; private set; }
    public int QuantidadeDependentes { get; private set; }
    public decimal ValorTotal { get; private set; }
    public string Endereco { get; private set; } = "";
    public string Dependentes { get; private set; } = "";
    public StatusIntencaoVenda Status { get; private set; } = StatusIntencaoVenda.AguardandoPagamento;
    public DateTime CriadoEm { get; private set; } = DateTime.UtcNow;
    public bool NotificacaoSuspensa { get; private set; }

    private IntencaoVenda() { }

    public IntencaoVenda(string nome, string email, string telefone, string cpf, Guid planoId, string planoNome,
        decimal valorPlano, int quantidadeDependentes, string endereco, string dependentes, DateTime? dataNascimento = null)
    {
        Nome = nome.Trim(); Email = email.Trim(); Telefone = telefone.Trim(); Cpf = cpf.Trim(); DataNascimento = dataNascimento?.Date; PlanoId = planoId;
        PlanoNome = planoNome.Trim(); ValorPlano = valorPlano; QuantidadeDependentes = quantidadeDependentes;
        ValorTotal = valorPlano + quantidadeDependentes * Dependente.Valor; Endereco = endereco.Trim(); Dependentes = dependentes.Trim();
    }

    public void AtualizarStatus(StatusIntencaoVenda status) => Status = status;

    /// <summary>Transicao exclusiva de pagamento externo confirmado e conciliado.</summary>
    public bool ConfirmarPagamentoAsaas()
    {
        if (Status == StatusIntencaoVenda.PagamentoEfetuado) return false;
        if (Status != StatusIntencaoVenda.AguardandoPagamento)
            throw new InvalidOperationException("Situacao de contratacao invalida para baixa Asaas.");
        Status = StatusIntencaoVenda.PagamentoEfetuado;
        return true;
    }

    /// <summary>Reverte confirmacao financeira somente apos estorno do mesmo pagamento Asaas.</summary>
    public bool ReverterPagamentoAsaas()
    {
        if (Status == StatusIntencaoVenda.AguardandoPagamento) return false;
        if (Status != StatusIntencaoVenda.PagamentoEfetuado)
            throw new InvalidOperationException("Situacao de contratacao invalida para estorno Asaas.");
        Status = StatusIntencaoVenda.AguardandoPagamento;
        return true;
    }

    public void SuspenderNotificacao() => NotificacaoSuspensa = true;
}
