using GCStock.Application.Abstractions;
using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

/// <summary>Descobre em qual turno de caixa uma operação (venda, devolução, cancelamento, fiado) entra.</summary>
internal static class CashSessions
{
    /// <summary>
    /// Turno aberto do caixa escolhido na tela (cabeçalho X-Caixa-Id). Sem escolha válida e com um só caixa aberto,
    /// usa esse. Sem caixa aberto (ou vários abertos sem escolha), devolve null: a operação fica sem caixa.
    /// </summary>
    public static async Task<Guid?> OpenIdAsync(GCStockDbContext db, ICurrentUserContext user, CancellationToken ct)
    {
        var open = await db.CashRegisterSessions
            .Where(s => s.CompanyId == user.CompanyId && s.Status == "aberto")
            .Select(s => new { s.Id, s.CashRegisterId })
            .ToListAsync(ct);
        if (open.Count == 0) return null;

        var chosen = user.CashRegisterId;
        if (chosen.HasValue)
        {
            var match = open.FirstOrDefault(s => s.CashRegisterId == chosen.Value);
            if (match is not null) return match.Id;
        }
        return open.Count == 1 ? open[0].Id : null;
    }

    /// <summary>Administrador da empresa: o dono ou funcionário com perfil "admin". Só ele vê os valores de todos os caixas.</summary>
    public static bool IsAdmin(ICurrentUserContext user) =>
        user.IsOwner || string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase);
}
