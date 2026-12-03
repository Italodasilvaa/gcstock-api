namespace GCStock.Application.Finance;

public record CashRegisterMovementDto(Guid Id, DateTime CreatedAt, string CreatedBy, string Kind, decimal Amount, string Reason);

/// <summary>Vendas numa forma de pagamento (para conferir Pix e cartão com o extrato).</summary>
public record PaymentModeTotalDto(string Mode, int Count, decimal Total);

/// <summary>
/// Turno aberto de um caixa, sem valores (qualquer usuário vê se o caixa está aberto e por quem). OpenedByMe = foi o
/// usuário logado que abriu (ele precisa fechar antes de sair do sistema).
/// </summary>
public record CashSessionBriefDto(Guid SessionId, DateTime OpenedAt, string OpenedBy, bool OpenedByMe);

/// <summary>Ponto de caixa (gaveta) e o turno aberto nele, se houver.</summary>
public record CashPointDto(Guid Id, string Name, bool Active, CashSessionBriefDto? OpenSession);

/// <summary>
/// Turno de um caixa. Dinheiro esperado na gaveta = troco inicial + vendas em dinheiro + fiado recebido em dinheiro +
/// reforços − sangrias − dinheiro devolvido a clientes. No turno fechado, ExpectedCash é o valor gravado no fechamento.
/// Difference = contado − esperado (negativo = faltou dinheiro).
/// </summary>
public record CashRegisterDto(
    Guid Id,
    Guid CashRegisterId,
    string CashRegisterName,
    string Status,
    DateTime OpenedAt,
    string OpenedBy,
    decimal OpeningAmount,
    DateTime? ClosedAt,
    string? ClosedBy,
    decimal CashSales,
    decimal ClientCashPayments,
    decimal Reinforcements,
    decimal Withdrawals,
    decimal CashRefunds,
    decimal ExpectedCash,
    decimal? CountedAmount,
    decimal? Difference,
    string? Notes,
    int SalesCount,
    decimal SalesTotal,
    List<PaymentModeTotalDto> SalesByMode,
    List<CashRegisterMovementDto> Movements);

/// <summary>O que um operador fez no dia, somando todos os caixas em que trabalhou.</summary>
public record OperatorDayDto(
    string Name,
    int SalesCount,
    decimal SalesTotal,
    decimal CashSales,
    List<PaymentModeTotalDto> SalesByMode,
    decimal ClientCashPayments,
    decimal Reinforcements,
    decimal Withdrawals,
    decimal CashRefunds);

/// <summary>
/// Resumo do dia: os turnos de caixa abertos na data e o que cada operador fez neles. O administrador vê todos; os demais,
/// só os turnos que abriram ou fecharam e a própria linha de operador.
/// </summary>
public record CashDaySummaryDto(DateOnly Date, bool IsFullView, List<CashRegisterDto> Sessions, List<OperatorDayDto> Operators);

public record SaveCashPointRequest(string Name, bool? Active);

public record OpenCashRegisterRequest(decimal OpeningAmount, string? Notes);

/// <param name="Kind">"sangria" (retirada) ou "reforco" (troco extra).</param>
public record CashRegisterMovementRequest(string Kind, decimal Amount, string? Reason);

public record CloseCashRegisterRequest(decimal CountedAmount, string? Notes);

public interface ICashRegisterService
{
    /// <summary>Caixas da empresa com o turno aberto de cada um. Cria o "Caixa 1" na primeira vez.</summary>
    Task<List<CashPointDto>> GetPointsAsync(CancellationToken ct);
    /// <summary>Só administrador. ArgumentException para nome inválido.</summary>
    Task<CashPointDto> CreatePointAsync(SaveCashPointRequest request, CancellationToken ct);
    /// <summary>Só administrador. null se não existir; InvalidOperationException ao desativar caixa aberto.</summary>
    Task<CashPointDto?> UpdatePointAsync(Guid id, SaveCashPointRequest request, CancellationToken ct);

    /// <summary>Detalhe de um turno: administrador vê todos; os demais, só os que abriram ou fecharam. null se não puder ver.</summary>
    Task<CashRegisterDto?> GetSessionAsync(Guid sessionId, CancellationToken ct);
    Task<CashDaySummaryDto> GetDaySummaryAsync(DateOnly date, CancellationToken ct);
    /// <summary>Turnos no período, mais recentes primeiro (administrador: todos; demais: os que abriram ou fecharam).</summary>
    Task<List<CashRegisterDto>> GetHistoryAsync(DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>null se o caixa não existir; InvalidOperationException se já estiver aberto ou inativo.</summary>
    Task<CashRegisterDto?> OpenAsync(Guid cashRegisterId, OpenCashRegisterRequest request, CancellationToken ct);
    /// <summary>InvalidOperationException se o turno não estiver aberto; ArgumentException para valor/tipo inválido.</summary>
    Task<CashRegisterDto?> AddMovementAsync(Guid sessionId, CashRegisterMovementRequest request, CancellationToken ct);
    /// <summary>InvalidOperationException se o turno não estiver aberto; ArgumentException para valor inválido.</summary>
    Task<CashRegisterDto?> CloseAsync(Guid sessionId, CloseCashRegisterRequest request, CancellationToken ct);
    /// <summary>
    /// Motivo para não vender agora (nenhum caixa aberto, ou vários abertos sem o caixa deste computador escolhido);
    /// null = pode vender.
    /// </summary>
    Task<string?> SaleBlockReasonAsync(CancellationToken ct);
    /// <summary>Fiado pago em dinheiro entra na gaveta do caixa em que o usuário está. Sem caixa aberto, não faz nada.</summary>
    Task RecordClientCashPaymentAsync(string clientName, decimal amount, CancellationToken ct);
}
