using GCStock.Application.Abstractions;
using GCStock.Application.Access;
using GCStock.Application.Auth;
using GCStock.Domain.Entities;
using GCStock.Infra.Database;
using GCStock.Infra.Mapping;
using GCStock.Infra.Security;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

public class AuthService(
    GCStockDbContext db,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    ICurrentUserContext currentUser,
    IPermissionChecker permissionChecker,
    LoginAttemptTracker loginAttempts) : IAuthService
{
    public async Task<AuthSessionDto> RegisterCompanyAsync(RegisterCompanyRequest request, CancellationToken ct)
    {
        var cleanEmail = request.Email.Trim().ToLowerInvariant();

        // Se já existe um Administrator com esse e-mail, a nova empresa é adicionada ao grupo dele
        // (mesmo dono, N empresas) em vez de criar um dono duplicado — mas só quem prova ser o dono (senha correta)
        // pode fazer isso: o cadastro é público e devolve um token de dono do grupo inteiro.
        var admin = await db.Administrators.FirstOrDefaultAsync(a => a.Email.ToLower() == cleanEmail, ct);
        if (admin is not null && loginAttempts.IsLocked(cleanEmail)) throw new LoginLockedException();
        if (admin is not null && !passwordHasher.Verify(request.Password ?? string.Empty, admin.PasswordHash))
        {
            loginAttempts.RegisterFailure(cleanEmail);
            throw new UnauthorizedAccessException(
                "Este e-mail já está cadastrado. Para adicionar outra empresa, informe a senha atual do dono.");
        }

        if (admin is null)
        {
            admin = new Administrator
            {
                Name = request.OwnerName,
                Email = request.Email,
                PasswordHash = passwordHasher.Hash(request.Password ?? "123456"),
            };
            db.Administrators.Add(admin);
        }

        var company = new Company
        {
            CorporateName = request.CorporateName,
            TradeName = string.IsNullOrWhiteSpace(request.TradeName) ? request.CorporateName : request.TradeName,
            Document = request.Document,
            OwnerId = admin.Id,
            Phone = request.Phone,
            Segment = string.IsNullOrWhiteSpace(request.Segment) ? "Açougue Boutique" : request.Segment,
            City = string.IsNullOrWhiteSpace(request.City) ? "São Paulo" : request.City,
            State = string.IsNullOrWhiteSpace(request.State) ? "SP" : request.State,
        };
        db.Companies.Add(company);

        db.Branches.Add(new Branch
        {
            CompanyId = company.Id,
            Name = company.TradeName,
            Location = $"{company.City} / {company.State}",
            Cnpj = company.Document,
            OperatorsCount = 1,
            Type = "matriz",
        });

        db.AlertSettings.Add(new AlertSetting { CompanyId = company.Id });

        if (request.Employees is { Count: > 0 })
        {
            foreach (var emp in request.Employees)
            {
                if (string.IsNullOrWhiteSpace(emp.Name) || string.IsNullOrWhiteSpace(emp.Email)) continue;

                db.Employees.Add(new Employee
                {
                    CompanyId = company.Id,
                    Name = emp.Name,
                    Email = emp.Email,
                    PasswordHash = passwordHasher.Hash(string.IsNullOrWhiteSpace(emp.Password) ? "123456" : emp.Password),
                    Role = string.IsNullOrWhiteSpace(emp.Role) ? "operador" : emp.Role,
                    Active = true,
                });
            }
        }

        await db.SaveChangesAsync(ct);

        db.AuditLogEntries.Add(new AuditLogEntry
        {
            CompanyId = company.Id,
            UserId = admin.Id,
            UserName = admin.Name,
            UserRole = "admin",
            Action = "criou",
            EntityType = "Empresa",
            EntityLabel = company.TradeName,
        });
        await db.SaveChangesAsync(ct);

        return await BuildSessionAsync(admin, company, employeeId: null, role: "admin", userName: admin.Name, ct: ct);
    }

    public async Task<AuthSessionDto?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var cleanEmail = request.Email.Trim().ToLowerInvariant();
        if (loginAttempts.IsLocked(cleanEmail)) throw new LoginLockedException();

        // 1. Dono/administrador (pode ter várias empresas — entra na mais recente).
        var admin = await db.Administrators.FirstOrDefaultAsync(a => a.Email.ToLower() == cleanEmail, ct);
        if (admin is not null && passwordHasher.Verify(request.Password ?? string.Empty, admin.PasswordHash))
        {
            var company = await db.Companies
                .Where(c => c.OwnerId == admin.Id && c.Active)
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (company is not null)
            {
                loginAttempts.RegisterSuccess(cleanEmail);
                return await BuildSessionAsync(admin, company, employeeId: null, role: "admin", userName: admin.Name, ct: ct);
            }
        }

        // 2. Funcionário cadastrado pelo administrador da empresa (vinculado a UMA empresa).
        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Email.ToLower() == cleanEmail && e.Active, ct);
        if (employee is not null && passwordHasher.Verify(request.Password ?? string.Empty, employee.PasswordHash))
        {
            // Funcionário de empresa desativada não entra.
            var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == employee.CompanyId && c.Active, ct);
            if (company is not null)
            {
                loginAttempts.RegisterSuccess(cleanEmail);
                var employeeAdmin = await db.Administrators.FirstAsync(a => a.Id == company.OwnerId, ct);
                return await BuildSessionAsync(employeeAdmin, company, employeeId: employee.Id, role: employee.Role, userName: employee.Name,
                    userId: employee.Id, userEmail: employee.Email, ct: ct);
            }
        }

        loginAttempts.RegisterFailure(cleanEmail);
        return null;
    }

    public async Task<AuthSessionDto?> GetCurrentSessionAsync(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return null;

        // Empresa desativada encerra a sessão de quem estava nela (o front volta para o login).
        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == currentUser.CompanyId && c.Active, ct);
        if (company is null) return null;

        var companyDto = await company.ToDtoAsync(db, ct);
        var user = new AuthUserDto(currentUser.UserId, currentUser.UserName, currentUser.UserEmail, currentUser.Role, currentUser.EmployeeId,
            await permissionChecker.GetCurrentAsync(ct));
        return new AuthSessionDto(user, companyDto, string.Empty, DateTime.UtcNow);
    }

    public async Task<AuthSessionDto?> RenewTokenAsync(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return null;

        var company = await db.Companies.FirstOrDefaultAsync(c => c.Id == currentUser.CompanyId && c.Active, ct);
        if (company is null) return null;

        var (token, _) = jwtTokenService.IssueToken(new JwtIssueRequest(
            currentUser.UserId, currentUser.UserName, currentUser.UserEmail, currentUser.Role, currentUser.CompanyId,
            AdministratorId: currentUser.AdministratorId,
            EmployeeId: currentUser.EmployeeId));

        var companyDto = await company.ToDtoAsync(db, ct);
        var userDto = new AuthUserDto(currentUser.UserId, currentUser.UserName, currentUser.UserEmail, currentUser.Role, currentUser.EmployeeId,
            await permissionChecker.GetCurrentAsync(ct));
        return new AuthSessionDto(userDto, companyDto, token, DateTime.UtcNow);
    }

    private async Task<AuthSessionDto> BuildSessionAsync(
        Administrator admin,
        Company company,
        Guid? employeeId,
        string role,
        string userName,
        CancellationToken ct,
        Guid? userId = null,
        string? userEmail = null)
    {
        var resolvedUserId = userId ?? admin.Id;
        var resolvedEmail = userEmail ?? admin.Email;

        var (token, _) = jwtTokenService.IssueToken(new JwtIssueRequest(
            resolvedUserId, userName, resolvedEmail, role, company.Id,
            AdministratorId: employeeId is null ? admin.Id : null,
            EmployeeId: employeeId));

        var companyDto = await company.ToDtoAsync(db, ct);
        // Dono: todas as permissões. Funcionário: as cadastradas (lidas do banco, pois o token ainda não existe como contexto).
        var permissions = employeeId is null
            ? [.. Permissions.AllKeys]
            : await db.Employees.Where(e => e.Id == employeeId).Select(e => e.Permissions).FirstOrDefaultAsync(ct) ?? [];
        var userDto = new AuthUserDto(resolvedUserId, userName, resolvedEmail, role, employeeId, permissions);
        return new AuthSessionDto(userDto, companyDto, token, DateTime.UtcNow);
    }
}
