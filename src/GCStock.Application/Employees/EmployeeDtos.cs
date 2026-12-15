namespace GCStock.Application.Employees;

public record EmployeeDto(
    Guid Id,
    Guid CompanyId,
    string Name,
    string Email,
    string Role,
    bool Active,
    DateOnly CreatedAt,
    decimal Salary,
    List<string> Permissions,
    DateOnly? HiredAt = null,
    DateOnly? TerminatedAt = null);

public record SaveEmployeeRequest(
    Guid? Id,
    string Name,
    string Email,
    string? Password,
    string? Role,
    bool? Active,
    decimal? Salary,
    // null = não altera. Só o dono da empresa pode definir (lista vazia remove todas).
    List<string>? Permissions = null,
    // Admissão/saída: só mudam quando HiredAt vem preenchido (formulário completo). Aí TerminatedAt nulo = ainda trabalha.
    DateOnly? HiredAt = null,
    DateOnly? TerminatedAt = null);
