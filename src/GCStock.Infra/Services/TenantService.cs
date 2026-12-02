using GCStock.Application.Abstractions;
using GCStock.Application.Access;
using GCStock.Application.Audit;
using GCStock.Application.Auth;
using GCStock.Application.Tenants;
using GCStock.Infra.Database;
using GCStock.Infra.Mapping;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

public class TenantService(
    GCStockDbContext db,
    ICurrentUserContext currentUser,
    IJwtTokenService jwtTokenService,
    IAuditRecorder audit) : ITenantService
{
    public async Task<List<CompanySummaryDto>> GetMyCompaniesAsync(bool includeInactive, CancellationToken ct)
    {
        var currentCompany = await db.Companies.FirstOrDefaultAsync(c => c.Id == currentUser.CompanyId, ct);
        if (currentCompany is null) return [];

        // Empresas desativadas só aparecem para o dono, e só quando pedidas (tela de gerenciar empresas).
        var withInactive = includeInactive && currentUser.IsOwner;
        var companies = await db.Companies
            .Where(c => c.OwnerId == currentCompany.OwnerId && (withInactive || c.Active))
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        var result = new List<CompanySummaryDto>();
        foreach (var c in companies)
        {
            result.Add(await c.ToDtoAsync(db, ct));
        }
        return result;
    }

    public async Task<AuthSessionDto?> SwitchCompanyAsync(Guid companyId, CancellationToken ct)
    {
        // Só é permitida entre empresas do mesmo Administrator (mesmo dono/grupo), e só para o próprio dono
        // (funcionário não troca de empresa).
        if (!currentUser.IsOwner) return null;

        var target = await db.Companies.FirstOrDefaultAsync(c => c.Id == companyId, ct);
        var current = await db.Companies.FirstOrDefaultAsync(c => c.Id == currentUser.CompanyId, ct);
        if (target is null || current is null || target.OwnerId != current.OwnerId || !target.Active) return null;

        var admin = await db.Administrators.FirstAsync(a => a.Id == currentUser.AdministratorId, ct);

        var (token, _) = jwtTokenService.IssueToken(new JwtIssueRequest(
            currentUser.UserId, currentUser.UserName, currentUser.UserEmail, currentUser.Role, target.Id,
            AdministratorId: admin.Id, EmployeeId: null));

        var companyDto = await target.ToDtoAsync(db, ct);
        var userDto = new AuthUserDto(currentUser.UserId, currentUser.UserName, currentUser.UserEmail, currentUser.Role, null, [.. Permissions.AllKeys]);
        return new AuthSessionDto(userDto, companyDto, token, DateTime.UtcNow);
    }

    public async Task<CompanySummaryDto?> UpdateCurrentCompanyAsync(UpdateCompanyRequest request, CancellationToken ct)
    {
        // Dados cadastrais: o dono ou funcionário com perfil Administrador. Gerente e operador não alteram.
        if (!currentUser.IsOwner && currentUser.Role != "admin") return null;

        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == currentUser.CompanyId, ct);
        // Sempre a empresa do token: um administrador só altera a empresa em que está logado.
        if (company is null) return null;

        return await ApplyCompanyDataAsync(company, request, ct);
    }

    public async Task<CompanySummaryDto?> UpdateCompanyAsync(Guid companyId, UpdateCompanyRequest request, CancellationToken ct)
    {
        var company = await FindOwnedCompanyAsync(companyId, ct);
        if (company is null) return null;

        return await ApplyCompanyDataAsync(company, request, ct);
    }

    public async Task<CompanySummaryDto?> DeactivateCompanyAsync(Guid companyId, CancellationToken ct)
    {
        var company = await FindOwnedCompanyAsync(companyId, ct);
        if (company is null) return null;
        if (!company.Active) return await company.ToDtoAsync(db, ct);

        // O dono precisa continuar tendo onde entrar: a última empresa ativa não pode ser desativada.
        var otherActive = await db.Companies.AnyAsync(c => c.OwnerId == company.OwnerId && c.Id != company.Id && c.Active, ct);
        if (!otherActive)
            throw new InvalidOperationException("Esta é a sua única empresa ativa e não pode ser excluída. Cadastre ou reative outra antes.");

        company.Active = false;
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("excluiu", "Empresa", company.TradeName, "Empresa desativada (os dados ficam guardados)", ct);

        return await company.ToDtoAsync(db, ct);
    }

    public async Task<CompanySummaryDto?> ReactivateCompanyAsync(Guid companyId, CancellationToken ct)
    {
        var company = await FindOwnedCompanyAsync(companyId, ct);
        if (company is null) return null;
        if (company.Active) return await company.ToDtoAsync(db, ct);

        company.Active = true;
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("editou", "Empresa", company.TradeName, "Empresa reativada", ct);

        return await company.ToDtoAsync(db, ct);
    }

    /// <summary>Empresa do mesmo grupo (mesmo dono) da sessão — só para o próprio dono; funcionário nunca acessa.</summary>
    private async Task<Domain.Entities.Company?> FindOwnedCompanyAsync(Guid companyId, CancellationToken ct)
    {
        if (!currentUser.IsOwner) return null;

        var current = await db.Companies.FirstOrDefaultAsync(c => c.Id == currentUser.CompanyId, ct);
        var target = await db.Companies.FirstOrDefaultAsync(c => c.Id == companyId, ct);
        if (current is null || target is null || target.OwnerId != current.OwnerId) return null;
        return target;
    }

    /// <summary>Valida e grava os dados cadastrais (lança ArgumentException quando falta campo obrigatório).</summary>
    private async Task<CompanySummaryDto> ApplyCompanyDataAsync(Domain.Entities.Company company, UpdateCompanyRequest request, CancellationToken ct)
    {
        var corporateName = request.CorporateName?.Trim() ?? string.Empty;
        var document = request.Document?.Trim() ?? string.Empty;
        if (corporateName.Length == 0) throw new ArgumentException("Informe a razão social.");
        if (document.Length == 0) throw new ArgumentException("Informe o CNPJ ou CPF.");

        var state = request.State?.Trim().ToUpperInvariant() ?? string.Empty;
        if (state.Length != 2) throw new ArgumentException("Informe a UF com 2 letras.");

        company.CorporateName = corporateName;
        company.TradeName = string.IsNullOrWhiteSpace(request.TradeName) ? corporateName : request.TradeName.Trim();
        company.Document = document;
        company.Phone = request.Phone?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(request.Segment)) company.Segment = request.Segment.Trim();
        if (!string.IsNullOrWhiteSpace(request.City)) company.City = request.City.Trim();
        company.State = state;

        // A matriz nasce com o nome, a cidade e o CNPJ da empresa: mantém em sincronia.
        var headquarters = await db.Branches.FirstOrDefaultAsync(b => b.CompanyId == company.Id && b.Type == "matriz", ct);
        if (headquarters is not null)
        {
            headquarters.Name = company.TradeName;
            headquarters.Location = $"{company.City} / {company.State}";
            headquarters.Cnpj = company.Document;
        }

        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("editou", "Empresa", company.TradeName, "Dados cadastrais", ct);

        return await company.ToDtoAsync(db, ct);
    }

    public async Task<List<BranchDto>> GetBranchesAsync(CancellationToken ct)
    {
        return await db.Branches
            .Where(b => b.CompanyId == currentUser.CompanyId)
            .Select(b => new BranchDto(b.Id, b.Name, b.Location, b.Cnpj, b.OperatorsCount, b.Active, b.Type))
            .ToListAsync(ct);
    }
}
