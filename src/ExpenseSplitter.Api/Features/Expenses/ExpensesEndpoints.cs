namespace ExpenseSplitter.Api.Features.Expenses;

/// <summary>The "drawer" for expenses. They live inside a group: /groups/{groupId}/expenses/...</summary>
public static class ExpensesEndpoints
{
    public static IEndpointRouteBuilder MapExpensesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/groups/{groupId:guid}/expenses").WithTags("Expenses");

        CreateExpense.Map(group);
        ListExpenses.Map(group);
        GetExpense.Map(group);
        UpdateExpense.Map(group);
        DeleteExpense.Map(group);

        return app;
    }
}
