using GCStock.Application.Access;
using GCStock.Application.Finance;

namespace GCStock.Api.Endpoints;

/// <summary>
/// Caixa do dia por gaveta (Caixa 1, Caixa 2...). Qualquer usuário logado vê se os caixas estão abertos (sem valores) e o
/// que ele mesmo fez; abrir, sangria, reforço e fechar exigem a permissão "Abrir e fechar caixa". Os valores de todos os
/// caixas e o cadastro de caixas são só do administrador (validado no serviço).
/// </summary>
public static class CashRegisterEndpoints
{
    public static void MapCashRegisterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/caixa-dia").WithTags("Caixa do dia").RequireAuthorization();

        // Caixas da empresa e se estão abertos (cria o "Caixa 1" na primeira vez).
        group.MapGet("/caixas", async (ICashRegisterService service, CancellationToken ct) =>
            Results.Ok(await service.GetPointsAsync(ct)));

        group.MapPost("/caixas", async (SaveCashPointRequest request, ICashRegisterService service, CancellationToken ct) =>
            await Run(async () => await service.CreatePointAsync(request, ct))).RequireAuthorization(Permissions.CashRegisterOperate);

        group.MapPut("/caixas/{id:guid}", async (Guid id, SaveCashPointRequest request, ICashRegisterService service, CancellationToken ct) =>
            await Run(() => service.UpdatePointAsync(id, request, ct))).RequireAuthorization(Permissions.CashRegisterOperate);

        group.MapPost("/caixas/{id:guid}/abrir", async (Guid id, OpenCashRegisterRequest request, ICashRegisterService service, CancellationToken ct) =>
            await Run(() => service.OpenAsync(id, request, ct))).RequireAuthorization(Permissions.CashRegisterOperate);

        // Detalhe de um turno (administrador: qualquer um; demais: os que abriram ou fecharam).
        group.MapGet("/sessoes/{id:guid}", async (Guid id, ICashRegisterService service, CancellationToken ct) =>
            await service.GetSessionAsync(id, ct) is { } dto ? Results.Ok(dto) : Results.NotFound(new { message = "Caixa não encontrado." }));

        group.MapPost("/sessoes/{id:guid}/movimentos", async (Guid id, CashRegisterMovementRequest request, ICashRegisterService service, CancellationToken ct) =>
            await Run(() => service.AddMovementAsync(id, request, ct))).RequireAuthorization(Permissions.CashRegisterOperate);

        group.MapPost("/sessoes/{id:guid}/fechar", async (Guid id, CloseCashRegisterRequest request, ICashRegisterService service, CancellationToken ct) =>
            await Run(() => service.CloseAsync(id, request, ct))).RequireAuthorization(Permissions.CashRegisterOperate);

        // Resumo do dia: turnos e o que cada operador fez (padrão: hoje).
        group.MapGet("/resumo", async (DateOnly? data, ICashRegisterService service, CancellationToken ct) =>
            Results.Ok(await service.GetDaySummaryAsync(data ?? Today(), ct)));

        // Turnos no período (padrão: últimos 30 dias; no máximo 1 ano).
        group.MapGet("/historico", async (DateOnly? de, DateOnly? ate, ICashRegisterService service, CancellationToken ct) =>
        {
            var to = ate ?? Today();
            var from = de ?? to.AddDays(-30);
            if (from < to.AddDays(-366)) from = to.AddDays(-366);
            return Results.Ok(await service.GetHistoryAsync(from, to, ct));
        });
    }

    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));

    private static async Task<IResult> Run<T>(Func<Task<T?>> action) where T : class
    {
        try
        {
            var result = await action();
            return result is null ? Results.NotFound(new { message = "Caixa não encontrado." }) : Results.Ok(result);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status403Forbidden);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Results.Conflict(new { message = ex.Message });
        }
    }
}
