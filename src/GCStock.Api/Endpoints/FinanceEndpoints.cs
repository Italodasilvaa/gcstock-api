using GCStock.Application.Access;
using GCStock.Application.Finance;

namespace GCStock.Api.Endpoints;

public static class FinanceEndpoints
{
    public static void MapFinanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/financeiro").WithTags("Financeiro").RequireAuthorization();

        group.MapGet("/contas-a-pagar", async (IPayableService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        group.MapPost("/contas-a-pagar", async (AddPayableRequest request, IPayableService service, CancellationToken ct) =>
            request.Category == "investimento"
                ? Results.BadRequest(new { message = "Investimento agora é um aporte de capital: lance em Gestão da Empresa > Aportes (entra no caixa como valor positivo)." })
                : Results.Created("/api/v1/financeiro/contas-a-pagar", await service.AddAsync(request, ct))).RequireAuthorization(Permissions.PayablesCreate);

        group.MapPut("/contas-a-pagar/{id:guid}", async (Guid id, UpdatePayableRequest request, IPayableService service, CancellationToken ct) =>
        {
            try
            {
                var updated = await service.UpdateAsync(id, request, ct);
                return updated is not null ? Results.Ok(updated) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.PayablesEdit);

        group.MapDelete("/contas-a-pagar/{id:guid}", async (Guid id, IPayableService service, CancellationToken ct) =>
        {
            try
            {
                return await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.PayablesDelete);

        // Reclassifica um lançamento: equipamento (feito com o capital, fora do resultado) ou despesa geral.
        group.MapPut("/contas-a-pagar/{id:guid}/categoria", async (Guid id, ChangePayableCategoryRequest request, IPayableService service, CancellationToken ct) =>
        {
            try
            {
                var changed = await service.ChangeCategoryAsync(id, request, ct);
                return changed is not null ? Results.Ok(changed) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.PayablesCreate);

        group.MapPost("/contas-a-pagar/{id:guid}/baixar", async (Guid id, SettlePayableRequest request, IPayableService service, CancellationToken ct) =>
        {
            var settled = await service.SettleAsync(id, request, ct);
            return settled is not null ? Results.Ok(settled) : Results.NotFound();
        }).RequireAuthorization(Permissions.PayablesSettle);

        group.MapGet("/clientes-a-receber", async (IReceivableService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        group.MapPost("/clientes-a-receber", async (AddReceivableRequest request, IReceivableService service, CancellationToken ct) =>
            Results.Created("/api/v1/financeiro/clientes-a-receber", await service.AddAsync(request, ct))).RequireAuthorization(Permissions.ReceivablesCreate);

        group.MapPut("/clientes-a-receber/{id:guid}", async (Guid id, UpdateReceivableRequest request, IReceivableService service, CancellationToken ct) =>
        {
            try
            {
                var updated = await service.UpdateAsync(id, request, ct);
                return updated is not null ? Results.Ok(updated) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.ReceivablesEdit);

        group.MapDelete("/clientes-a-receber/{id:guid}", async (Guid id, IReceivableService service, CancellationToken ct) =>
        {
            try
            {
                return await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.ReceivablesDelete);

        group.MapPost("/clientes-a-receber/{id:guid}/liquidar", async (Guid id, IReceivableService service, CancellationToken ct) =>
        {
            var settled = await service.SettleAsync(id, ct);
            return settled is not null ? Results.Ok(settled) : Results.NotFound();
        }).RequireAuthorization(Permissions.ReceivablesSettle);

        group.MapGet("/liquidacoes-cartao", async (ICardSettlementService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        group.MapPost("/liquidacoes-cartao/{id:guid}/antecipar", async (Guid id, ICardSettlementService service, CancellationToken ct) =>
        {
            try
            {
                await service.AnticipateAsync(id, ct);
                return Results.Ok();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.CardsAnticipate);

        // Situação financeira do período (entradas, vendas, custo, lucro, despesas e resultado). Padrão: mês atual.
        group.MapGet("/resultado", async (DateOnly? de, DateOnly? ate, IFinancialSummaryService service, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)); // data em Brasília
            var from = de ?? new DateOnly(today.Year, today.Month, 1);
            var to = ate ?? from.AddMonths(1).AddDays(-1);
            return Results.Ok(await service.GetAsync(from, to, ct));
        });

        // Caixa da empresa (regime de caixa): saldo, entradas, saídas e extrato do período. Padrão: mês atual.
        group.MapGet("/caixa", async (DateOnly? de, DateOnly? ate, ICashService service, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
            var from = de ?? new DateOnly(today.Year, today.Month, 1);
            var to = ate ?? from.AddMonths(1).AddDays(-1);
            return Results.Ok(await service.GetAsync(from, to, ct));
        });

        // Dinheiro mês a mês de um ano (entrou, saiu para estoque, investimentos e despesas). Padrão: ano atual.
        group.MapGet("/caixa/mensal", async (int? ano, ICashService service, CancellationToken ct) =>
        {
            var year = ano ?? DateTime.UtcNow.AddHours(-3).Year;
            return Results.Ok(await service.GetMonthlyAsync(year, ct));
        });

        // Para onde foi o capital aplicado na loja (foto de hoje).
        group.MapGet("/caixa/capital", async (ICashService service, CancellationToken ct) =>
            Results.Ok(await service.GetCapitalOverviewAsync(ct)));

        group.MapGet("/aportes", async (ICashService service, CancellationToken ct) =>
            Results.Ok(await service.GetContributionsAsync(ct)));

        group.MapPost("/aportes", async (AddCapitalContributionRequest request, ICashService service, CancellationToken ct) =>
        {
            try
            {
                return Results.Created("/api/v1/financeiro/aportes", await service.AddContributionAsync(request, ct));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.CapitalManage);

        group.MapPut("/aportes/{id:guid}", async (Guid id, AddCapitalContributionRequest request, ICashService service, CancellationToken ct) =>
        {
            try
            {
                var updated = await service.UpdateContributionAsync(id, request, ct);
                return updated is not null ? Results.Ok(updated) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.CapitalManage);

        group.MapDelete("/aportes/{id:guid}", async (Guid id, ICashService service, CancellationToken ct) =>
            await service.DeleteContributionAsync(id, ct) ? Results.NoContent() : Results.NotFound())
            .RequireAuthorization(Permissions.CapitalManage);

        // Balanço mês a mês de um ano (padrão: ano atual).
        group.MapGet("/balanco-mensal", async (int? ano, IFinancialSummaryService service, CancellationToken ct) =>
        {
            var year = ano ?? DateTime.UtcNow.AddHours(-3).Year;
            return Results.Ok(await service.GetMonthlyAsync(year, ct));
        });

        // Lucro por lote no período (vendas e perdas do período; padrão: mês atual).
        group.MapGet("/lucro-por-lote", async (DateOnly? de, DateOnly? ate, IFinancialSummaryService service, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
            var from = de ?? new DateOnly(today.Year, today.Month, 1);
            var to = ate ?? from.AddMonths(1).AddDays(-1);
            return Results.Ok(await service.GetLotProfitsAsync(from, to, ct));
        });

        group.MapGet("/vendas", async (ISalesHistoryService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));
    }
}
