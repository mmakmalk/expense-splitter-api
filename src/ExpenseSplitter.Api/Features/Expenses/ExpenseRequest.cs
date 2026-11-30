using System.ComponentModel.DataAnnotations;
using ExpenseSplitter.Domain.Expenses;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ExpenseSplitter.Api.Features.Expenses;

/// <summary>The body of POST (add) and PUT (change) an expense: the same fields in both.</summary>
public sealed record ExpenseRequest(
    [property: Required, MaxLength(Expense.DescriptionMaxLength)] string Description,
    [property: Required] decimal? Amount,
    [property: Required] Guid? PaidByUserId,
    [property: Required] SplitMethod? SplitMethod,
    [property: Required, MinLength(1), MaxLength(Expense.MaxParticipants)] List<ExpenseRequest.Participant> Participants,
    uint? Version = null)
{
    // Version: ignored when adding; REQUIRED when changing (PUT) - the "version" the client last saw (decision 15A).

    /// <summary>Amount is used for Exact split, Weight for Percent and Shares, neither for Equal.</summary>
    public sealed record Participant([property: Required] Guid? UserId, decimal? Amount, int? Weight);

    /// <summary>
    /// Turns API decimals into grosze and participants into domain objects.
    /// Returns a 400 problem instead when something can't be converted.
    /// </summary>
    public ProblemHttpResult? TryConvert(out long amountMinor, out List<SplitParticipant> participants)
    {
        participants = new List<SplitParticipant>(Participants.Count);
        if (ApiAmount.ToMinor(Amount!.Value) is not { } total)
        {
            amountMinor = 0;
            return ExpenseQueries.InvalidExpense("Amount must have at most 2 decimal places and be at most 100 000 000.00.");
        }

        amountMinor = total;
        foreach (var p in Participants)
        {
            // Validation attributes don't look inside null list items: `"participants": [null]` lands here.
            if (p?.UserId is not { } participantId)
            {
                return ExpenseQueries.InvalidExpense("Every participant needs a userId.");
            }

            long? exactMinor = null;
            if (p.Amount is { } exact && (exactMinor = ApiAmount.ToMinor(exact)) is null)
            {
                return ExpenseQueries.InvalidExpense("Each amount must have at most 2 decimal places and be at most 100 000 000.00.");
            }

            participants.Add(new SplitParticipant(participantId, exactMinor, p.Weight));
        }

        return null;
    }
}
