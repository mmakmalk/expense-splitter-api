using ExpenseSplitter.Api.Features.Expenses;
using ExpenseSplitter.Domain.Settlements;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ExpenseSplitter.Api.Features.Settlements;

/// <summary>A recorded repayment as the API returns it.</summary>
public sealed record SettlementDetails(
    Guid Id, Guid GroupId, Guid FromUserId, Guid ToUserId, decimal Amount, string Currency, Guid RecordedByUserId, DateTimeOffset CreatedAt)
{
    public static SettlementDetails From(Settlement s) => new(
        s.Id, s.GroupId, s.FromUserId, s.ToUserId, ApiAmount.FromMinor(s.AmountMinor), s.CurrencyCode, s.RecordedByUserId, s.CreatedAt);
}

internal static class SettlementProblems
{
    public static ProblemHttpResult NotFound() =>
        TypedResults.Problem("There is no such repayment in this group.", statusCode: StatusCodes.Status404NotFound, title: "Repayment not found");

    public static ProblemHttpResult NotAParty() =>
        TypedResults.Problem("You can only record a repayment you made or received.", statusCode: StatusCodes.Status403Forbidden, title: "Not allowed");

    public static ProblemHttpResult NotAPartyToDelete() =>
        TypedResults.Problem("Only the person who paid or the person who received can delete a repayment.", statusCode: StatusCodes.Status403Forbidden, title: "Not allowed");

    public static ProblemHttpResult Invalid(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest, title: "Invalid repayment");
}
