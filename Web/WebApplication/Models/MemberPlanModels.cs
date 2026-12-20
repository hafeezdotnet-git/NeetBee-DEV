namespace iTutor.Web.Models;

/// <summary>One row of dbo.UserPlans for the member's My Plans page.</summary>
public sealed record EnrolledPlan(
    int Id, string PlanCode, string PlanName, DateTime StartsUtc, DateTime? ExpiresUtc, long? PaymentId, decimal? Amount)
{
    public string State(DateTime nowUtc) =>
        StartsUtc > nowUtc ? "upcoming" : ExpiresUtc is { } end && end <= nowUtc ? "expired" : "active";
}

/// <summary>Study/MyPlans: current plan, every plan enrolled in, and every payment.</summary>
public sealed class MyPlansViewModel
{
    public string PlanCode { get; init; } = "free";
    public PaymentPlanRow? CurrentPlan { get; init; }
    public EnrolledPlan? CurrentEnrolment { get; init; }
    public IReadOnlyList<EnrolledPlan> Enrolled { get; init; } = [];
    public IReadOnlyList<PaymentRow> Payments { get; init; } = [];
    /// <summary>Active plans priced above the current one (upgrade suggestions).</summary>
    public IReadOnlyList<PaymentPlanRow> Upgrades { get; init; } = [];
    /// <summary>False when the plan or payment tables could not be read.</summary>
    public bool Loaded { get; init; } = true;
}

/// <summary>Study/PaymentResult: the outcome of one of the member's payments (or a labelled preview).</summary>
public sealed class PaymentResultViewModel
{
    public required PaymentRow Payment { get; init; }
    public PaymentPlanRow? Plan { get; init; }
    public bool IsPreview { get; init; }
}
