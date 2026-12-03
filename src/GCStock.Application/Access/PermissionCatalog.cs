namespace GCStock.Application.Access;

/// <summary>Permissão configurável por funcionário. <paramref name="Group"/> agrupa por tela/módulo no cadastro de funcionários.</summary>
public record PermissionInfo(string Key, string Label, string Description, string Group);

/// <summary>
/// Permissões granulares atribuídas a funcionários: as operações de escrita (criar/editar/excluir) de cada tela e o acesso
/// às telas (o menu só mostra a tela a quem tem alguma permissão dela). O dono da empresa (Administrator) possui todas
/// implicitamente, sem cadastro. Para criar uma nova permissão de escrita: adicione a constante e a entrada em
/// <see cref="All"/> e proteja a rota com <c>.RequireAuthorization(Permissions.Xxx)</c>; a policy é registrada sozinha e
/// o front exibe a opção.
/// </summary>
public static class Permissions
{
    // Acesso às telas (menu). Hoje controlam o que aparece no menu e as rotas da tela; as consultas (GET) da API ainda
    // são liberadas a qualquer usuário logado, porque uma tela usa dados de outras (ex.: o PDV lista clientes).
    public const string DashboardView = "dashboard.ver";
    public const string KitsView = "kits.ver";
    public const string StockView = "estoque.ver";
    public const string PurchasesView = "compras.ver";
    public const string SalesHistoryView = "vendas.historico";
    public const string FinanceView = "financeiro.ver";
    public const string ClientsView = "clientes.ver";
    public const string ReportsView = "relatorios.ver";
    public const string ActivitiesView = "atividades.ver";
    public const string CompanyView = "gestao.ver";

    /// <summary>Permissões de acesso a telas: valem no menu e nas rotas da tela, não protegem rotas da API.</summary>
    public static readonly IReadOnlyList<string> ScreenAccess =
    [
        DashboardView, KitsView, StockView, PurchasesView, SalesHistoryView, FinanceView, ClientsView,
        ReportsView, ActivitiesView, CompanyView,
    ];

    // Produtos
    public const string ProductsCreate = "produtos.criar";
    public const string ProductsEdit = "produtos.editar";
    public const string ProductsDelete = "produtos.excluir";

    // Categorias de produto
    public const string CategoriesCreate = "categorias.criar";
    public const string CategoriesEdit = "categorias.editar";
    public const string CategoriesDelete = "categorias.excluir";

    // Kits de churrasco
    public const string KitsCreate = "kits.criar";
    public const string KitsEdit = "kits.editar";
    public const string KitsDelete = "kits.excluir";

    // Compras / Entradas
    public const string PurchasesCreate = "compras.criar";
    public const string PurchasesEdit = "compras.editar";
    public const string PurchasesDelete = "compras.excluir";

    // Vendas (PDV)
    public const string SalesCreate = "vendas.criar";
    /// <summary>Vender com preço diferente do cadastro (validado no PosService, não por rota).</summary>
    public const string SalesEditPrice = "vendas.alterar-preco";
    /// <summary>Cancelar (estornar) uma venda já finalizada.</summary>
    public const string SalesCancel = "vendas.cancelar";
    /// <summary>Vender a prazo acima do limite de crédito do cliente (validado no PosService, não por rota).</summary>
    public const string SalesExceedCredit = "vendas.exceder-limite";
    /// <summary>Ver no histórico as vendas de todos (sem ela, só as próprias; validado no endpoint, não por rota).</summary>
    public const string SalesViewAll = "vendas.ver-todas";

    // Caixa do dia
    /// <summary>Abrir e fechar caixa, sangria e reforço. Ver os valores de todos os caixas é só do administrador.</summary>
    public const string CashRegisterOperate = "caixa.operar";

    // Clientes
    public const string ClientsCreate = "clientes.criar";
    public const string ClientsEdit = "clientes.editar";
    public const string ClientsDelete = "clientes.excluir";

    // Funcionários (a atribuição de permissões é exclusiva do dono)
    public const string EmployeesCreate = "funcionarios.criar";
    public const string EmployeesEdit = "funcionarios.editar";
    public const string EmployeesDelete = "funcionarios.excluir";

    // Perdas de estoque
    public const string LossesCreate = "perdas.registrar";
    public const string LossesUndo = "perdas.desfazer";

    // Gestão da empresa
    public const string CapitalManage = "aportes.gerenciar";

    // Financeiro
    public const string PayablesCreate = "contas-pagar.criar";
    public const string PayablesSettle = "contas-pagar.baixar";
    public const string PayablesDelete = "contas-pagar.excluir";
    public const string PayablesEdit = "contas-pagar.editar";
    public const string ReceivablesEdit = "contas-receber.editar";
    public const string ReceivablesDelete = "contas-receber.excluir";
    public const string ReceivablesCreate = "contas-receber.criar";
    public const string ReceivablesSettle = "contas-receber.liquidar";
    public const string CardsAnticipate = "cartoes.antecipar";

    // Configurações
    public const string FeesCreate = "taxas.criar";
    public const string FeesEdit = "taxas.editar";
    public const string FeesDelete = "taxas.excluir";
    public const string AlertsEdit = "alertas.editar";

    public static readonly IReadOnlyList<PermissionInfo> All =
    [
        new(DashboardView, "Ver o Dashboard", "Acessar o painel com o resumo do dia, alertas e indicadores.", "Dashboard"),

        new(ProductsCreate, "Cadastrar produtos", "Criar novos produtos no estoque.", "Produtos"),
        new(ProductsEdit, "Editar produtos", "Alterar dados, preços e estoque dos produtos.", "Produtos"),
        new(ProductsDelete, "Excluir produtos", "Remover produtos do estoque.", "Produtos"),

        new(CategoriesCreate, "Criar categorias", "Criar categorias de produto.", "Categorias de produto"),
        new(CategoriesEdit, "Editar categorias", "Renomear e reordenar categorias de produto.", "Categorias de produto"),
        new(CategoriesDelete, "Excluir categorias", "Remover categorias de produto.", "Categorias de produto"),

        new(KitsView, "Ver kits de churrasco", "Acessar a tela de kits (só consulta, sem as permissões abaixo).", "Kits de churrasco"),
        new(KitsCreate, "Criar kits de churrasco", "Montar novos kits de churrasco.", "Kits de churrasco"),
        new(KitsEdit, "Editar kits de churrasco", "Alterar componentes, preço e imagem dos kits.", "Kits de churrasco"),
        new(KitsDelete, "Excluir kits de churrasco", "Remover kits de churrasco.", "Kits de churrasco"),

        new(StockView, "Ver o estoque", "Acessar o estoque, os lotes e a tabela de preços.", "Estoque"),

        new(PurchasesView, "Ver compras", "Acessar a tela de compras e entradas (só consulta, sem as permissões abaixo).", "Compras"),
        new(PurchasesCreate, "Lançar compras", "Registrar novas entradas de compra.", "Compras"),
        new(PurchasesEdit, "Editar pedidos de compra", "Alterar entradas de compra já lançadas (compra paga: só fornecedor e nota) e registrar devolução do fornecedor.", "Compras"),
        new(PurchasesDelete, "Cancelar pedidos de compra", "Cancelar uma entrada de compra lançada por engano (estorna estoque e custo; só se nada dela foi vendido). O histórico é mantido.", "Compras"),

        new(SalesCreate, "Realizar vendas", "Acessar o PDV e finalizar vendas.", "Vendas (PDV)"),
        new(SalesHistoryView, "Ver histórico de vendas", "Acessar o histórico de vendas (só consulta; cancelar exige a permissão abaixo).", "Vendas (PDV)"),
        new(SalesCancel, "Cancelar vendas", "Cancelar (estornar) vendas já finalizadas e registrar devolução parcial de itens: devolve o estoque apto e ajusta o financeiro.", "Vendas (PDV)"),
        new(SalesEditPrice, "Alterar preço na venda", "Mudar o preço de um item no carrinho do PDV, vendendo por valor diferente do cadastro.", "Vendas (PDV)"),
        new(SalesViewAll, "Ver vendas de todos", "No histórico de vendas, ver as vendas de todos os operadores. Sem esta permissão, cada um vê só as vendas que fez.", "Vendas (PDV)"),
        new(SalesExceedCredit, "Exceder limite de crédito", "Autorizar uma venda a prazo que faz o saldo em aberto do cliente passar do limite de crédito dele. A exceção fica registrada.", "Vendas (PDV)"),

        new(CashRegisterOperate, "Abrir e fechar caixa", "Abrir o caixa com o troco, fazer sangria e reforço e fechar contando o dinheiro da gaveta. Ao entrar no sistema com todos os caixas fechados, abre direto a tela do caixa.", "Caixa do dia"),

        new(ClientsView, "Ver clientes", "Acessar a tela de clientes (só consulta, sem as permissões abaixo).", "Clientes"),
        new(ClientsCreate, "Cadastrar clientes", "Criar novos clientes.", "Clientes"),
        new(ClientsEdit, "Editar clientes", "Alterar dados e limite de crédito dos clientes.", "Clientes"),
        new(ClientsDelete, "Excluir clientes", "Apagar clientes sem contas a receber em aberto.", "Clientes"),

        new(EmployeesCreate, "Cadastrar funcionários", "Criar o acesso de novos funcionários.", "Funcionários"),
        new(EmployeesEdit, "Editar funcionários", "Alterar dados, senha e acesso de funcionários.", "Funcionários"),
        new(EmployeesDelete, "Excluir funcionários", "Remover o acesso de funcionários.", "Funcionários"),

        new(LossesCreate, "Registrar perdas", "Lançar perdas de estoque (vencimento, quebra, furto...) com o valor do prejuízo; abate do estoque.", "Perdas e quebras"),
        new(LossesUndo, "Desfazer perdas", "Desfazer uma perda lançada por engano; devolve a quantidade ao estoque.", "Perdas e quebras"),

        new(CompanyView, "Ver gestão da empresa", "Acessar a gestão da empresa: caixa da empresa, aportes, despesas e folha.", "Gestão da empresa"),
        new(CapitalManage, "Lançar aportes no caixa", "Registrar e excluir aportes de capital (dinheiro colocado na empresa).", "Gestão da empresa"),

        new(FinanceView, "Ver o financeiro", "Acessar o financeiro: resultado (DRE), mês a mês, contas a pagar e a receber, cartões e lotes.", "Financeiro"),

        new(PayablesCreate, "Lançar contas a pagar", "Criar títulos de contas a pagar.", "Contas a pagar"),
        new(PayablesSettle, "Dar baixa em contas a pagar", "Marcar contas a pagar como pagas.", "Contas a pagar"),
        new(PayablesEdit, "Editar contas a pagar", "Corrigir descrição, valor, vencimento e categoria de despesas lançadas.", "Contas a pagar"),
        new(PayablesDelete, "Excluir despesas lançadas", "Apagar uma despesa ou equipamento lançado por engano (sai do caixa e do resultado).", "Contas a pagar"),

        new(ReceivablesCreate, "Lançar contas a receber", "Criar títulos de contas a receber.", "Contas a receber"),
        new(ReceivablesEdit, "Editar contas a receber", "Corrigir título a receber em aberto (vendas só mudam o vencimento).", "Contas a receber"),
        new(ReceivablesDelete, "Excluir contas a receber", "Apagar título a receber manual em aberto.", "Contas a receber"),
        new(ReceivablesSettle, "Liquidar contas a receber", "Marcar contas a receber como recebidas.", "Contas a receber"),

        new(CardsAnticipate, "Antecipar recebíveis de cartão", "Antecipar liquidações de cartão.", "Cartões"),

        new(FeesCreate, "Criar taxas de pagamento", "Cadastrar formas de pagamento e suas taxas.", "Configurações"),
        new(FeesEdit, "Editar taxas de pagamento", "Alterar, ativar/desativar e reordenar taxas.", "Configurações"),
        new(FeesDelete, "Excluir taxas de pagamento", "Remover formas de pagamento cadastradas.", "Configurações"),
        new(AlertsEdit, "Editar alertas sanitários", "Alterar a configuração dos alertas de validade.", "Configurações"),

        new(ReportsView, "Ver relatórios", "Acessar os relatórios.", "Relatórios"),
        new(ActivitiesView, "Ver atividades da equipe", "Acessar o registro de tudo o que a equipe fez no sistema.", "Atividades da equipe"),
    ];

    public static IReadOnlyList<string> AllKeys { get; } = All.Select(p => p.Key).ToList();

    public static bool IsValid(string? key) => key is not null && AllKeys.Contains(key);
}
