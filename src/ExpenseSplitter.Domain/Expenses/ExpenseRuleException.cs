namespace ExpenseSplitter.Domain.Expenses;

/// <summary>An expense breaks a business rule (e.g. exact amounts don't add up). The API turns it into 400.</summary>
public sealed class ExpenseRuleException(string message) : Exception(message);
