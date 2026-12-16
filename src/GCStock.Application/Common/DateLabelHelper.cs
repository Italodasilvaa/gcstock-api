namespace GCStock.Application.Common;

/// <summary>Rótulos relativos em pt-BR para datas de vencimento (ex: "Vence hoje", "Em 5 dias", "Vencido há 2 dias").</summary>
public static class DateLabelHelper
{
    public static string DueLabelFor(DateOnly dueDate)
    {
        var diffDays = dueDate.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).DayNumber;

        if (diffDays < 0)
        {
            var abs = Math.Abs(diffDays);
            return $"Vencido há {abs} dia{(abs == 1 ? string.Empty : "s")}";
        }

        if (diffDays == 0) return "Vence hoje";
        if (diffDays == 1) return "Amanhã";
        return $"Em {diffDays} dias";
    }

    /// <summary>
    /// Situação de um título em aberto calculada no dia: o status gravado só é atualizado quando o título é criado
    /// ou editado, então "a_vencer" de ontem já pode estar vencido hoje. Título pago/recebido fica como está.
    /// </summary>
    public static (string Status, string Label) OpenStatusFor(string storedStatus, string storedLabel, DateOnly dueDate)
    {
        if (storedStatus is not ("a_vencer" or "vencido")) return (storedStatus, storedLabel);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        return (dueDate < today ? "vencido" : "a_vencer", DueLabelFor(dueDate));
    }
}
