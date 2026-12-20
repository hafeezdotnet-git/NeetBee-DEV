namespace iTutor.Web.Models;

/// <summary>A member found by the search at the top of Admin > Payments, with whether they have paid.</summary>
public sealed record PaymentMember(
    int UserId, string UserName, string Email, string? Mobile, string? FullName, bool IsActive,
    int PaymentCount, decimal TotalPaid, DateTime? LastPaidUtc,
    string? CurrentPlanCode, string? CurrentPlanName, DateTime? PlanExpiresUtc)
{
    /// <summary>Paid = has a plan running now.</summary>
    public bool HasPaid => CurrentPlanCode is not null;
}

/// <summary>One payment in Admin > Payments (dbo.PaymentTransactions).</summary>
public sealed record PaymentRow(
    long Id, int UserId, string UserName, string Email, string? Mobile, string? FullName,
    string? PlanCode, string? PlanName, decimal Amount, string Currency, string Method, string? MethodDetail,
    string Status, string? Description, string Gateway, string? Reference, string? FailureReason,
    DateTime CreatedUtc, DateTime? PaidUtc, string? RecordedBy, string? Notes,
    DateTime? PlanStartsUtc, DateTime? PlanExpiresUtc);

/// <summary>Filters shared by the payment list and the reports.</summary>
public sealed class PaymentFilter
{
    public string? Search { get; set; }
    public int? UserId { get; set; }
    public string? Status { get; set; }
    public string? Plan { get; set; }
    public string? Method { get; set; }
    /// <summary>India dates, inclusive.</summary>
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public sealed record PaymentSummary(decimal TotalCollected, int SuccessfulPayments, int PayingMembers, decimal ThisMonth, int FailedPayments);

/// <summary>Admin > Payments page.</summary>
public sealed class AdminPaymentsViewModel
{
    public string? MemberSearch { get; init; }
    public IReadOnlyList<PaymentMember> Members { get; init; } = [];
    public PaymentMember? SelectedMember { get; init; }
    public PaymentFilter Filter { get; init; } = new();
    public IReadOnlyList<PaymentRow> Payments { get; init; } = [];
    public bool Truncated { get; init; }
    public PaymentSummary Summary { get; init; } = new(0, 0, 0, 0, 0);
    public IReadOnlyList<PaymentPlanRow> Plans { get; init; } = [];
    public string? LoadError { get; init; }
}

/// <summary>Printable report (Admin > Payments > Generate report).</summary>
public sealed class PaymentReportViewModel
{
    public string Title { get; init; } = "";
    public PaymentMember? Member { get; init; }
    public PaymentFilter Filter { get; init; } = new();
    public IReadOnlyList<PaymentRow> Payments { get; init; } = [];
    public DateTimeOffset GeneratedAt { get; init; }
    public string GeneratedBy { get; init; } = "";
}

/// <summary>Labels for payment methods and statuses.</summary>
public static class PaymentLabels
{
    public static readonly IReadOnlyList<(string Code, string Label)> ManualMethods =
        [("upi", "UPI"), ("banktransfer", "Bank transfer"), ("cash", "Cash"), ("cheque", "Cheque"), ("card", "Card"), ("other", "Other")];

    public static string Method(string code) => code switch
    {
        "upi" => "UPI", "banktransfer" => "Bank transfer", "cash" => "Cash", "cheque" => "Cheque", "card" => "Card",
        "netbanking" => "Net banking", "other" => "Other", _ => code
    };

    public static string Status(string code) => code switch
    {
        "success" => "Paid", "failed" => "Failed", "pending" => "Pending", _ => code
    };
}
