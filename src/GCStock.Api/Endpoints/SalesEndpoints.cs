using GCStock.Application.Abstractions;
using GCStock.Application.Access;
using GCStock.Application.Sales;

namespace GCStock.Api.Endpoints;

public static class SalesEndpoints
{
    public static void MapSalesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/vendas").WithTags("Vendas").RequireAuthorization();

        // Histórico de vendas do PDV, com itens, preços e forma de pagamento (inclui as canceladas). Cada operador vê só as
        // vendas que fez; o dono, o perfil Administrador e quem tem "Ver vendas de todos" veem as da empresa inteira.
        // Com ?de=&ate= (dias de Brasília) vêm todas as vendas do período; sem, as 1000 mais recentes.
        group.MapGet("/", async (DateOnly? de, DateOnly? ate, ISaleService service, ICurrentUserContext user, IPermissionChecker permissions, CancellationToken ct) =>
        {
            var seesAll = user.IsOwner
                || string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase)
                || await permissions.HasAsync(Permissions.SalesViewAll, ct);
            return Results.Ok(await service.GetAllAsync(seesAll ? null : user.UserName, ct, de, ate));
        });

        // Cancelamento (estorno): devolve o estoque e desfaz o recebível. Exige a permissão "vendas.cancelar".
        group.MapPost("/{saleId:guid}/cancelar", async (Guid saleId, CancelSaleRequest request, ISaleService service, CancellationToken ct) =>
        {
            try
            {
                var result = await service.CancelAsync(saleId, request.Reason, ct);
                return result is not null ? Results.Ok(result) : Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.SalesCancel);

        // Devolução parcial: devolve ao estoque o que está apto para revenda, lança perda no resto e abate o financeiro.
        group.MapPost("/{saleId:guid}/devolucao", async (Guid saleId, ReturnSaleRequest request, ISaleService service, CancellationToken ct) =>
        {
            try
            {
                var result = await service.ReturnItemsAsync(saleId, request, ct);
                return result is not null ? Results.Ok(result) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        }).RequireAuthorization(Permissions.SalesCancel);
    }
}
