using GCStock.Application.Tenants;

namespace GCStock.Api.Endpoints;

public static class TenantEndpoints
{
    public static void MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tenants").WithTags("Tenants").RequireAuthorization();

        group.MapGet("/my-companies", async (bool? incluirInativas, ITenantService service, CancellationToken ct) =>
            Results.Ok(await service.GetMyCompaniesAsync(incluirInativas ?? false, ct)));

        group.MapPost("/switch", async (SwitchCompanyRequest request, ITenantService service, CancellationToken ct) =>
        {
            var session = await service.SwitchCompanyAsync(request.CompanyId, ct);
            return session is not null ? Results.Ok(session) : Results.BadRequest(new { message = "Troca de empresa não permitida." });
        });

        // Dados cadastrais da empresa ativa: dono ou funcionário Administrador (validado no serviço).
        group.MapPut("/current", async (UpdateCompanyRequest request, ITenantService service, CancellationToken ct) =>
        {
            try
            {
                var company = await service.UpdateCurrentCompanyAsync(request, ct);
                return company is not null
                    ? Results.Ok(company)
                    : Results.Json(new { message = "Só o dono ou um administrador pode alterar os dados da empresa." }, statusCode: StatusCodes.Status403Forbidden);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        // Gerenciar as empresas do grupo: só o dono (validado no serviço).
        group.MapPut("/{id:guid}", async (Guid id, UpdateCompanyRequest request, ITenantService service, CancellationToken ct) =>
        {
            try
            {
                var company = await service.UpdateCompanyAsync(id, request, ct);
                return company is not null ? Results.Ok(company) : OwnerOnly();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        // "Excluir" empresa = desativar: os dados ficam guardados e o dono pode reativar.
        group.MapDelete("/{id:guid}", async (Guid id, ITenantService service, CancellationToken ct) =>
        {
            try
            {
                var company = await service.DeactivateCompanyAsync(id, ct);
                return company is not null ? Results.Ok(company) : OwnerOnly();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        });

        group.MapPost("/{id:guid}/reativar", async (Guid id, ITenantService service, CancellationToken ct) =>
        {
            var company = await service.ReactivateCompanyAsync(id, ct);
            return company is not null ? Results.Ok(company) : OwnerOnly();
        });

        group.MapGet("/filiais", async (ITenantService service, CancellationToken ct) =>
            Results.Ok(await service.GetBranchesAsync(ct)));
    }

    private static IResult OwnerOnly() =>
        Results.Json(new { message = "Só o dono pode gerenciar as empresas do grupo." }, statusCode: StatusCodes.Status403Forbidden);
}

public record SwitchCompanyRequest(Guid CompanyId);

