namespace GCStock.Domain.Entities;

/// <summary>
/// Ponto de caixa da loja (a gaveta física): "Caixa 1", "Caixa 2"... O caixa não é de uma pessoa: vários operadores
/// vendem no mesmo caixa e cada operação guarda quem a fez.
/// </summary>
public class CashRegister
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid CompanyId { get; set; }
    public Company? Company { get; set; }

    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<CashRegisterSession> Sessions { get; set; } = [];
}

/// <summary>
/// Um turno de um caixa: abre com o troco inicial, recebe sangrias e reforços e fecha com a contagem do dinheiro da
/// gaveta. Um turno aberto por caixa. Vendas, devoluções, cancelamentos e fiados em dinheiro ficam ligados ao turno do
/// caixa em que foram feitos, com o nome de quem fez.
/// </summary>
public class CashRegisterSession
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid CompanyId { get; set; }
    public Company? Company { get; set; }

    public Guid CashRegisterId { get; set; }
    public CashRegister? CashRegister { get; set; }

    /// <summary>"aberto" | "fechado".</summary>
    public string Status { get; set; } = "aberto";

    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public string OpenedBy { get; set; } = string.Empty;
    /// <summary>Id de quem abriu (funcionário ou dono).</summary>
    public Guid OpenedById { get; set; }
    /// <summary>Troco colocado na gaveta na abertura.</summary>
    public decimal OpeningAmount { get; set; }

    public DateTime? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    public Guid? ClosedById { get; set; }
    /// <summary>Dinheiro que deveria estar na gaveta no fechamento (gravado no momento do fechamento).</summary>
    public decimal? ExpectedAmount { get; set; }
    /// <summary>Dinheiro contado na gaveta no fechamento.</summary>
    public decimal? CountedAmount { get; set; }
    public string? Notes { get; set; }

    public List<CashRegisterMovement> Movements { get; set; } = [];
}

/// <summary>Movimento de dinheiro na gaveta fora das vendas. Amount é sempre positivo; Kind define se entra ou sai.</summary>
public class CashRegisterMovement
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid SessionId { get; set; }
    public CashRegisterSession? Session { get; set; }

    /// <summary>"sangria" (retirada, sai) | "reforco" (troco extra, entra) | "recebimento_fiado" (cliente pagou em dinheiro, entra).</summary>
    public string Kind { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
}
