using GCStock.Application.Abstractions;
using GCStock.Application.Audit;
using GCStock.Application.Finance;
using GCStock.Domain.Entities;
using GCStock.Domain.Services;
using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

/// <summary>
/// Caixa do dia por gaveta (Caixa 1, Caixa 2...): abertura com troco, sangrias e reforços, fechamento com a contagem do
/// dinheiro e o resumo do dia por operador. Vários operadores vendem no mesmo caixa; cada operação guarda quem a fez.
/// Só o administrador (dono ou perfil admin) vê os valores de todos os caixas; os demais veem o que eles mesmos fizeram.
/// </summary>
public class CashRegisterService(GCStockDbContext db, ICurrentUserContext currentUser, IAuditRecorder audit) : ICashRegisterService
{
    // Horário de Brasília (UTC-3): a data do caixa é a data local da abertura.
    private static readonly TimeSpan BrazilOffset = TimeSpan.FromHours(-3);
    private static readonly System.Globalization.CultureInfo PtBr = new("pt-BR");
    private const int NotesMax = 500;
    private const int ReasonMax = 300;
    private const string AdminOnly = "Só o administrador pode gerenciar os caixas.";

    private Guid UserKey => currentUser.EmployeeId ?? currentUser.AdministratorId ?? currentUser.UserId;
    private bool IsAdmin => CashSessions.IsAdmin(currentUser);

    // ---- Caixas (gavetas)

    public async Task<List<CashPointDto>> GetPointsAsync(CancellationToken ct)
    {
        var companyId = currentUser.CompanyId;
        if (!await db.CashRegisters.AnyAsync(c => c.CompanyId == companyId, ct))
        {
            db.CashRegisters.Add(new CashRegister { CompanyId = companyId, Name = "Caixa 1" });
            await db.SaveChangesAsync(ct);
        }

        var points = await db.CashRegisters
            .Where(c => c.CompanyId == companyId)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new
            {
                c.Id, c.Name, c.Active,
                Open = c.Sessions.Where(s => s.Status == "aberto").Select(s => new { s.Id, s.OpenedAt, s.OpenedBy, s.OpenedById }).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var me = UserKey;
        return [.. points.Select(p => new CashPointDto(
            p.Id, p.Name, p.Active,
            p.Open is null ? null : new CashSessionBriefDto(p.Open.Id, p.Open.OpenedAt, p.Open.OpenedBy, p.Open.OpenedById == me)))];
    }

    public async Task<CashPointDto> CreatePointAsync(SaveCashPointRequest request, CancellationToken ct)
    {
        if (!IsAdmin) throw new UnauthorizedAccessException(AdminOnly);
        var name = ValidName(request.Name);
        var point = new CashRegister { CompanyId = currentUser.CompanyId, Name = name, Active = request.Active ?? true };
        db.CashRegisters.Add(point);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("criou", "Caixa do dia", name, null, ct);
        return new CashPointDto(point.Id, point.Name, point.Active, null);
    }

    public async Task<CashPointDto?> UpdatePointAsync(Guid id, SaveCashPointRequest request, CancellationToken ct)
    {
        if (!IsAdmin) throw new UnauthorizedAccessException(AdminOnly);
        var point = await db.CashRegisters.FirstOrDefaultAsync(c => c.Id == id && c.CompanyId == currentUser.CompanyId, ct);
        if (point is null) return null;
        var open = await db.CashRegisterSessions.FirstOrDefaultAsync(s => s.CashRegisterId == id && s.Status == "aberto", ct);
        if (request.Active == false && open is not null)
            throw new InvalidOperationException("Feche este caixa antes de desativá-lo.");

        point.Name = ValidName(request.Name);
        if (request.Active is not null) point.Active = request.Active.Value;
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("editou", "Caixa do dia", point.Name, point.Active ? null : "desativado", ct);
        return new CashPointDto(point.Id, point.Name, point.Active,
            open is null ? null : new CashSessionBriefDto(open.Id, open.OpenedAt, open.OpenedBy, open.OpenedById == UserKey));
    }

    // ---- Consultas

    public async Task<CashRegisterDto?> GetSessionAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await FindAsync(sessionId, ct);
        if (session is null || !CanSee(session)) return null;
        return await ToDtoAsync(session, ct);
    }

    public async Task<List<CashRegisterDto>> GetHistoryAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from) (from, to) = (to, from);
        var sessions = await VisibleSessions(from, to).OrderByDescending(s => s.OpenedAt).ToListAsync(ct);
        var result = new List<CashRegisterDto>();
        foreach (var session in sessions) result.Add(await ToDtoAsync(session, ct));
        return result;
    }

    public async Task<CashDaySummaryDto> GetDaySummaryAsync(DateOnly date, CancellationToken ct)
    {
        var companyId = currentUser.CompanyId;
        var (fromUtc, toUtc) = DayRange(date, date);

        // Turnos abertos na data (todos, para somar o que cada operador fez neles).
        var daySessionIds = await db.CashRegisterSessions
            .Where(s => s.CompanyId == companyId && s.OpenedAt >= fromUtc && s.OpenedAt < toUtc)
            .Select(s => s.Id)
            .ToListAsync(ct);

        var visible = await VisibleSessions(date, date).OrderBy(s => s.OpenedAt).ToListAsync(ct);
        var sessions = new List<CashRegisterDto>();
        foreach (var session in visible) sessions.Add(await ToDtoAsync(session, ct));

        var sales = await db.SaleRecords
            .Where(s => s.CompanyId == companyId && s.CashRegisterSessionId != null && daySessionIds.Contains(s.CashRegisterSessionId.Value))
            .Select(s => new { s.SoldBy, s.PaymentMode, s.Total, s.Status })
            .ToListAsync(ct);
        var movements = await db.CashRegisterMovements
            .Where(m => daySessionIds.Contains(m.SessionId))
            .Select(m => new { m.CreatedBy, m.Kind, m.Amount })
            .ToListAsync(ct);
        var returns = await db.SaleReturns
            .Where(r => r.CompanyId == companyId && r.CashRegisterSessionId != null && daySessionIds.Contains(r.CashRegisterSessionId.Value)
                        && r.CashRefundAmount > 0 && r.SaleRecord!.PaymentMode == "dinheiro")
            .Select(r => new { Name = r.CreatedBy, Amount = r.CashRefundAmount })
            .ToListAsync(ct);
        var cancels = await db.SaleRecords
            .Where(s => s.CompanyId == companyId && s.CancelCashRegisterSessionId != null && daySessionIds.Contains(s.CancelCashRegisterSessionId.Value)
                        && s.Status == "cancelada" && s.PaymentMode == "dinheiro")
            .Select(s => new { Name = s.CanceledBy ?? string.Empty, Amount = s.Total })
            .ToListAsync(ct);

        var names = sales.Select(s => s.SoldBy)
            .Concat(movements.Select(m => m.CreatedBy))
            .Concat(returns.Select(r => r.Name))
            .Concat(cancels.Select(c => c.Name))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (!IsAdmin) names = [.. names.Where(n => string.Equals(n, currentUser.UserName, StringComparison.OrdinalIgnoreCase))];

        bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var operators = names.Select(name =>
        {
            var mine = sales.Where(s => Same(s.SoldBy, name)).ToList();
            var valid = mine.Where(s => s.Status != "cancelada").ToList();
            decimal Moves(string kind) => movements.Where(m => m.Kind == kind && Same(m.CreatedBy, name)).Sum(m => m.Amount);
            return new OperatorDayDto(
                name,
                valid.Count,
                valid.Sum(s => s.Total),
                mine.Where(s => s.PaymentMode == "dinheiro").Sum(s => s.Total),
                [.. valid.GroupBy(s => s.PaymentMode)
                    .Select(g => new PaymentModeTotalDto(g.Key, g.Count(), g.Sum(s => s.Total)))
                    .OrderByDescending(x => x.Total)],
                Moves("recebimento_fiado"),
                Moves("reforco"),
                Moves("sangria"),
                returns.Where(r => Same(r.Name, name)).Sum(r => r.Amount) + cancels.Where(c => Same(c.Name, name)).Sum(c => c.Amount));
        })
        .OrderByDescending(o => o.SalesTotal)
        .ToList();

        return new CashDaySummaryDto(date, IsAdmin, sessions, operators);
    }

    // ---- Operação

    public async Task<CashRegisterDto?> OpenAsync(Guid cashRegisterId, OpenCashRegisterRequest request, CancellationToken ct)
    {
        if (request.OpeningAmount < 0) throw new ArgumentException("O troco inicial não pode ser negativo.");
        var point = await db.CashRegisters.FirstOrDefaultAsync(c => c.Id == cashRegisterId && c.CompanyId == currentUser.CompanyId, ct);
        if (point is null) return null;
        if (!point.Active) throw new InvalidOperationException($"O {point.Name} está desativado.");

        var alreadyOpen = $"O {point.Name} já está aberto.";
        if (await db.CashRegisterSessions.AnyAsync(s => s.CashRegisterId == point.Id && s.Status == "aberto", ct))
            throw new InvalidOperationException(alreadyOpen);

        var session = new CashRegisterSession
        {
            CompanyId = currentUser.CompanyId,
            CashRegisterId = point.Id,
            CashRegister = point,
            OpenedBy = currentUser.UserName,
            OpenedById = UserKey,
            OpeningAmount = CashDrawer.Round(request.OpeningAmount),
            Notes = Clip(request.Notes, NotesMax),
        };
        db.CashRegisterSessions.Add(session);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            // Dois cliques ao mesmo tempo: o índice único (um turno aberto por caixa) barra o segundo.
            throw new InvalidOperationException(alreadyOpen);
        }

        await audit.RecordAsync("abriu", "Caixa do dia", $"{point.Name} • troco inicial {session.OpeningAmount.ToString("C", PtBr)}", session.Notes, ct);
        return await ToDtoAsync(session, ct);
    }

    public async Task<CashRegisterDto?> AddMovementAsync(Guid sessionId, CashRegisterMovementRequest request, CancellationToken ct)
    {
        var session = await FindAsync(sessionId, ct);
        if (session is null) return null;
        if (session.Status != "aberto") throw new InvalidOperationException("Este caixa já foi fechado.");

        var kind = request.Kind?.Trim().ToLowerInvariant() ?? string.Empty;
        var amount = CashDrawer.Round(request.Amount);
        var current = await ToDtoAsync(session, ct);
        CashDrawer.ValidateMovement(kind, amount, current.ExpectedCash);

        var movement = new CashRegisterMovement
        {
            SessionId = session.Id,
            Kind = kind,
            Amount = amount,
            Reason = Clip(request.Reason, ReasonMax) ?? string.Empty,
            CreatedBy = currentUser.UserName,
        };
        db.CashRegisterMovements.Add(movement);
        await db.SaveChangesAsync(ct);
        session.Movements.Add(movement);

        await audit.RecordAsync(
            "registrou", "Caixa do dia",
            $"{(kind == "sangria" ? "Sangria" : "Reforço")} de {amount.ToString("C", PtBr)} • {session.CashRegister?.Name}", movement.Reason, ct);
        return await ToDtoAsync(session, ct);
    }

    public async Task<CashRegisterDto?> CloseAsync(Guid sessionId, CloseCashRegisterRequest request, CancellationToken ct)
    {
        if (request.CountedAmount < 0) throw new ArgumentException("O valor contado não pode ser negativo.");
        var session = await FindAsync(sessionId, ct);
        if (session is null) return null;
        if (session.Status != "aberto") throw new InvalidOperationException("Este caixa já foi fechado.");

        session.ClosedAt = DateTime.UtcNow;
        var summary = await ToDtoAsync(session, ct);

        session.Status = "fechado";
        session.ClosedBy = currentUser.UserName;
        session.ClosedById = UserKey;
        session.ExpectedAmount = summary.ExpectedCash;
        session.CountedAmount = CashDrawer.Round(request.CountedAmount);
        var closingNotes = Clip(request.Notes, NotesMax);
        if (closingNotes is not null)
            session.Notes = Clip(string.IsNullOrWhiteSpace(session.Notes) ? closingNotes : $"{session.Notes} | {closingNotes}", NotesMax);
        await db.SaveChangesAsync(ct);

        var difference = session.CountedAmount.Value - summary.ExpectedCash;
        await audit.RecordAsync(
            "fechou", "Caixa do dia",
            $"{session.CashRegister?.Name} • esperado {summary.ExpectedCash.ToString("C", PtBr)} • contado {session.CountedAmount.Value.ToString("C", PtBr)} • diferença {difference.ToString("C", PtBr)}",
            closingNotes, ct);
        return await ToDtoAsync(session, ct);
    }

    public async Task<string?> SaleBlockReasonAsync(CancellationToken ct)
    {
        if (await CashSessions.OpenIdAsync(db, currentUser, ct) is not null) return null;
        var anyOpen = await db.CashRegisterSessions.AnyAsync(s => s.CompanyId == currentUser.CompanyId && s.Status == "aberto", ct);
        return anyOpen
            ? "Há mais de um caixa aberto. Escolha em qual caixa você está vendendo."
            : "O caixa está fechado. Abra o caixa (ou chame o responsável) para vender.";
    }

    public async Task RecordClientCashPaymentAsync(string clientName, decimal amount, CancellationToken ct)
    {
        if (amount <= 0) return;
        var sessionId = await CashSessions.OpenIdAsync(db, currentUser, ct);
        if (sessionId is null) return;
        db.CashRegisterMovements.Add(new CashRegisterMovement
        {
            SessionId = sessionId.Value,
            Kind = "recebimento_fiado",
            Amount = CashDrawer.Round(amount),
            Reason = Clip($"Fiado pago em dinheiro: {clientName}", ReasonMax)!,
            CreatedBy = currentUser.UserName,
        });
        await db.SaveChangesAsync(ct);
    }

    // ---- Apoio

    /// <summary>Administrador vê todos os turnos; os demais, os que eles mesmos abriram ou fecharam.</summary>
    private bool CanSee(CashRegisterSession session) =>
        IsAdmin || session.OpenedById == UserKey || session.ClosedById == UserKey;

    private IQueryable<CashRegisterSession> VisibleSessions(DateOnly from, DateOnly to)
    {
        var (fromUtc, toUtc) = DayRange(from, to);
        var query = db.CashRegisterSessions
            .Include(s => s.Movements)
            .Include(s => s.CashRegister)
            .Where(s => s.CompanyId == currentUser.CompanyId && s.OpenedAt >= fromUtc && s.OpenedAt < toUtc);
        if (!IsAdmin)
        {
            var me = UserKey;
            query = query.Where(s => s.OpenedById == me || s.ClosedById == me);
        }
        return query;
    }

    private static (DateTime From, DateTime To) DayRange(DateOnly from, DateOnly to) => (
        DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue) - BrazilOffset, DateTimeKind.Utc),
        DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue) - BrazilOffset, DateTimeKind.Utc));

    private Task<CashRegisterSession?> FindAsync(Guid sessionId, CancellationToken ct) =>
        db.CashRegisterSessions
            .Include(s => s.Movements)
            .Include(s => s.CashRegister)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.CompanyId == currentUser.CompanyId, ct);

    private static string ValidName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0) throw new ArgumentException("Informe o nome do caixa (ex.: Caixa 2).");
        return trimmed.Length <= 60 ? trimmed : trimmed[..60];
    }

    private static string? Clip(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    /// <summary>Resumo do turno: vendas, devoluções e cancelamentos ligados a ele, mais os movimentos da gaveta.</summary>
    private async Task<CashRegisterDto> ToDtoAsync(CashRegisterSession session, CancellationToken ct)
    {
        var companyId = session.CompanyId;

        var sales = await db.SaleRecords
            .Where(s => s.CompanyId == companyId && s.CashRegisterSessionId == session.Id)
            .Select(s => new { s.PaymentMode, s.Total, s.Status })
            .ToListAsync(ct);
        // Toda venda em dinheiro feita neste turno entrou na gaveta, mesmo se cancelada depois: o dinheiro devolvido no
        // cancelamento sai do caixa em que o cancelamento foi feito (abaixo).
        var cashSales = sales.Where(s => s.PaymentMode == "dinheiro").Sum(s => s.Total);

        var returnRefunds = await db.SaleReturns
            .Where(r => r.CompanyId == companyId && r.CashRegisterSessionId == session.Id && r.CashRefundAmount > 0
                        && r.SaleRecord!.PaymentMode == "dinheiro")
            .SumAsync(r => (decimal?)r.CashRefundAmount, ct) ?? 0m;
        var canceledHere = await db.SaleRecords
            .Where(s => s.CompanyId == companyId && s.CancelCashRegisterSessionId == session.Id
                        && s.Status == "cancelada" && s.PaymentMode == "dinheiro")
            .SumAsync(s => (decimal?)s.Total, ct) ?? 0m;
        var cashRefunds = returnRefunds + canceledHere;

        decimal Moves(string kind) => session.Movements.Where(m => m.Kind == kind).Sum(m => m.Amount);
        var clientCash = Moves("recebimento_fiado");
        var reinforcements = Moves("reforco");
        var withdrawals = Moves("sangria");

        var expected = session.Status == "fechado" && session.ExpectedAmount.HasValue
            ? session.ExpectedAmount.Value
            : CashDrawer.Expected(session.OpeningAmount, cashSales, clientCash, reinforcements, withdrawals, cashRefunds);

        var valid = sales.Where(s => s.Status != "cancelada").ToList();
        var byMode = valid
            .GroupBy(s => s.PaymentMode)
            .Select(g => new PaymentModeTotalDto(g.Key, g.Count(), g.Sum(s => s.Total)))
            .OrderByDescending(x => x.Total)
            .ToList();

        return new CashRegisterDto(
            session.Id, session.CashRegisterId, session.CashRegister?.Name ?? "Caixa", session.Status,
            session.OpenedAt, session.OpenedBy, session.OpeningAmount,
            session.Status == "fechado" ? session.ClosedAt : null, session.ClosedBy,
            cashSales, clientCash, reinforcements, withdrawals, cashRefunds,
            expected,
            session.CountedAmount,
            session.CountedAmount.HasValue ? session.CountedAmount.Value - expected : null,
            session.Notes,
            valid.Count, valid.Sum(s => s.Total), byMode,
            [.. session.Movements.OrderBy(m => m.CreatedAt)
                .Select(m => new CashRegisterMovementDto(m.Id, m.CreatedAt, m.CreatedBy, m.Kind, m.Amount, m.Reason))]);
    }
}
