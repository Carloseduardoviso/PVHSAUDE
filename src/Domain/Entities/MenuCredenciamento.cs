namespace PVHSAUDE.Domain.Entities;

public class MenuCredenciamento
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Nome { get; private set; } = string.Empty;
    public Guid? MenuPaiId { get; private set; }
    public MenuCredenciamento? MenuPai { get; private set; }
    public ICollection<MenuCredenciamento> Submenus { get; private set; } = new List<MenuCredenciamento>();
    public bool Ativo { get; private set; } = true;
    public int Ordem { get; private set; }
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime AtualizadoEmUtc { get; private set; } = DateTime.UtcNow;

    private MenuCredenciamento() { }

    public MenuCredenciamento(string nome, Guid? menuPaiId = null, int ordem = 0)
    {
        Atualizar(nome, menuPaiId, ordem);
    }

    public void Atualizar(string nome, Guid? menuPaiId, int ordem)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new ArgumentException("Informe o nome do menu.", nameof(nome));
        Nome = nome.Trim();
        MenuPaiId = menuPaiId;
        Ordem = ordem < 0 ? 0 : ordem;
        AtualizadoEmUtc = DateTime.UtcNow;
    }

    public void DefinirAtivo(bool ativo)
    {
        Ativo = ativo;
        AtualizadoEmUtc = DateTime.UtcNow;
    }
}
