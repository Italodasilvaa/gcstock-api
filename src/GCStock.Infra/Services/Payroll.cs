using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

/// <summary>
/// Folha de pagamento lançada no resultado: o salário de cada funcionário entra em cada mês em que ele estava na empresa
/// (da data de admissão até a data de saída). Antes era o salário de quem está ativo HOJE vezes os meses do período,
/// o que cobrava salário em meses antes da contratação e apagava do passado quem foi desligado.
/// O acesso ao sistema (Ativo) não conta: dá para desligar o login de quem continua trabalhando.
/// </summary>
internal static class Payroll
{
    public static bool EmployedIn(DateOnly hiredAt, DateOnly? terminatedAt, DateOnly monthStart, DateOnly monthEnd) =>
        hiredAt <= monthEnd && (terminatedAt is null || terminatedAt.Value >= monthStart);

    /// <summary>
    /// Soma, mês a mês, os salários de quem estava empregado em cada mês tocado pelo período. Meses depois do mês atual
    /// não entram (salário ainda não aconteceu).
    /// </summary>
    public static async Task<decimal> ForPeriodAsync(
        GCStockDbContext db, Guid companyId, DateOnly from, DateOnly to, DateOnly today, CancellationToken ct)
    {
        var employees = await db.Employees
            .Where(e => e.CompanyId == companyId && e.Salary > 0)
            .Select(e => new { e.Salary, e.HiredAt, e.TerminatedAt })
            .ToListAsync(ct);
        if (employees.Count == 0) return 0m;

        var lastMonth = new DateOnly(today.Year, today.Month, 1);
        var total = 0m;
        for (var month = new DateOnly(from.Year, from.Month, 1); month <= to && month <= lastMonth; month = month.AddMonths(1))
        {
            var monthEnd = month.AddMonths(1).AddDays(-1);
            total += employees.Where(e => EmployedIn(e.HiredAt, e.TerminatedAt, month, monthEnd)).Sum(e => e.Salary);
        }
        return total;
    }

    /// <summary>Folha mensal de hoje: quem já foi admitido e não saiu.</summary>
    public static async Task<decimal> CurrentMonthlyAsync(GCStockDbContext db, Guid companyId, DateOnly today, CancellationToken ct) =>
        await db.Employees
            .Where(e => e.CompanyId == companyId && e.HiredAt <= today && (e.TerminatedAt == null || e.TerminatedAt >= today))
            .SumAsync(e => (decimal?)e.Salary, ct) ?? 0m;
}
