using GCStock.Application.Auth;

namespace GCStock.Application.Tenants;

public record BranchDto(
    Guid Id,
    string Name,
    string Location,
    string Cnpj,
    int OperatorsCount,
    bool Active,
    string Type);

public record UpdateCompanyRequest(
    string CorporateName,
    string? TradeName,
    string Document,
    string? Phone,
    string? Segment,
    string? City,
    string? State);

public interface ITenantService
{
    /// <summary>Empresas do mesmo Administrator (dono) da sessão ativa — usado no seletor de empresas e na transferência de funcionários.
    /// Por padrão só as ativas; <paramref name="includeInactive"/> traz também as desativadas (para o dono reativar).</summary>
    Task<List<CompanySummaryDto>> GetMyCompaniesAsync(bool includeInactive, CancellationToken ct);

    /// <summary>Troca a empresa ativa. Só é permitida entre empresas do mesmo Administrator, e só para o próprio dono
    /// (funcionário não troca de empresa). Retorna null quando a troca não é permitida.</summary>
    Task<AuthSessionDto?> SwitchCompanyAsync(Guid companyId, CancellationToken ct);

    Task<List<BranchDto>> GetBranchesAsync(CancellationToken ct);

    /// <summary>Altera os dados cadastrais da empresa ativa (dono ou funcionário Administrador). Retorna null quando quem chama não tem acesso.
    /// Lança ArgumentException quando um campo obrigatório vem vazio.</summary>
    Task<CompanySummaryDto?> UpdateCurrentCompanyAsync(UpdateCompanyRequest request, CancellationToken ct);

    /// <summary>Altera os dados cadastrais de qualquer empresa do grupo do dono (só o dono). Retorna null quando quem chama
    /// não é o dono ou a empresa não é do grupo dele. Lança ArgumentException quando um campo obrigatório vem vazio.</summary>
    Task<CompanySummaryDto?> UpdateCompanyAsync(Guid companyId, UpdateCompanyRequest request, CancellationToken ct);

    /// <summary>Desativa (exclusão lógica) uma empresa do grupo do dono: some das listas e ninguém mais entra nela,
    /// mas os dados ficam guardados. Retorna null sem acesso; lança InvalidOperationException quando é a última empresa ativa.</summary>
    Task<CompanySummaryDto?> DeactivateCompanyAsync(Guid companyId, CancellationToken ct);

    /// <summary>Reativa uma empresa desativada do grupo do dono. Retorna null sem acesso.</summary>
    Task<CompanySummaryDto?> ReactivateCompanyAsync(Guid companyId, CancellationToken ct);
}
