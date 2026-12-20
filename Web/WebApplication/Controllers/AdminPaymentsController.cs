using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Admin > Plans & Offers > Payments: search a member to see whether they have paid, list and filter payments
/// (click a row for the details), record a payment received outside the site, and generate reports (CSV or printable)
/// for all members or one member.
/// </summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/Payments")]
public sealed class AdminPaymentsController(
    PaymentAdminStore payments, PaymentPlanStore plans, IUserPlanService userPlans, ILogger<AdminPaymentsController> logger) : Controller
{
    private string Actor => User.Identity?.Name ?? "admin";
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-IN");

    [HttpGet("")]
    public async Task<IActionResult> Index(string? find, int? user, [FromQuery] PaymentFilter filter, CancellationToken ct)
    {
        ViewData["Title"] = "Payments";
        ViewData["Active"] = "payments";
        filter.UserId = user;

        try
        {
            IReadOnlyList<PaymentMember> members = string.IsNullOrWhiteSpace(find) ? [] : await payments.SearchMembersAsync(find.Trim(), ct);
            var selected = user is { } id ? await payments.GetMemberAsync(id, ct) : null;
            var rows = await payments.ListAsync(filter, PaymentAdminStore.MaxRows + 1, ct);
            return View("~/Views/AdminPayments/Index.cshtml", new AdminPaymentsViewModel
            {
                MemberSearch = find,
                Members = members,
                SelectedMember = selected,
                Filter = filter,
                Payments = rows.Take(PaymentAdminStore.MaxRows).ToList(),
                Truncated = rows.Count > PaymentAdminStore.MaxRows,
                Summary = await payments.SummaryAsync(ct),
                Plans = await plans.ListAsync(ct)
            });
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Admin > Payments could not be loaded");
            return View("~/Views/AdminPayments/Index.cshtml", new AdminPaymentsViewModel
            {
                MemberSearch = find,
                Filter = filter,
                LoadError = "Payments could not be loaded. Check the database connection and that Database\\049_payments_admin.sql has been run."
            });
        }
    }

    /// <summary>The popup shown when a member in the search results is clicked: their plan, totals and every payment.</summary>
    [HttpGet("Member/{id:int}")]
    public async Task<IActionResult> MemberDetails(int id, CancellationToken ct)
    {
        var member = await payments.GetMemberAsync(id, ct);
        if (member is null) return NotFound();
        var rows = await payments.ListAsync(new PaymentFilter { UserId = id }, 200, ct);
        return PartialView("~/Views/AdminPayments/_MemberDetails.cshtml", (member, rows));
    }

    /// <summary>Records money received outside the site (UPI, bank transfer, cash, cheque) and gives the member the plan.</summary>
    [HttpPost("Record")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Record(
        string? member, string? plan, decimal amount, string? method, string? reference, DateOnly? paidOn, DateOnly? validUntil,
        string? notes, CancellationToken ct)
    {
        reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        var todayIndia = DateOnly.FromDateTime(DateTime.UtcNow + PaymentAdminStore.India);
        var paidDay = paidOn ?? todayIndia;

        if (string.IsNullOrWhiteSpace(member)) return Fail("Enter the member's email, user name or mobile number.");
        if (!PaymentLabels.ManualMethods.Any(m => m.Code == method)) return Fail("Choose how the member paid.");
        if (amount <= 0 || amount > 100_000) return Fail("The amount must be between ₹1 and ₹1,00,000.");
        if (reference is { Length: > 100 }) return Fail("The reference must be 100 characters or fewer.");
        if (method is "upi" or "banktransfer" or "cheque" && reference is null)
            return Fail("Enter the UPI / bank transaction id (UTR) or cheque number, so the payment can be traced.");
        if (notes is { Length: > 400 }) return Fail("Notes must be 400 characters or fewer.");
        if (paidDay > todayIndia) return Fail("The payment date cannot be in the future.");
        if (validUntil is { } until && until <= paidDay) return Fail("\"Plan valid until\" must be after the payment date.");

        try
        {
            var found = await payments.FindMemberExactAsync(member, ct);
            if (found is null)
                return Fail($"No single member matches \"{member.Trim()}\". Use their exact email, user name or mobile number (search above to find it).");
            var planRow = await plans.GetAsync(plan ?? "", ct);
            if (planRow is null) return Fail("Choose the plan the member paid for.");
            if (reference is not null && await payments.ReferenceExistsAsync(reference, ct))
                return Fail($"A payment with reference \"{reference}\" is already recorded.");

            // The day the money arrived (India time); a time of day is added so today's payment starts at once.
            var paidUtc = paidDay == todayIndia ? DateTime.UtcNow.AddMinutes(-1) : paidDay.ToDateTime(new TimeOnly(12, 0)) - PaymentAdminStore.India;
            DateTime? untilUtc = validUntil is { } v ? v.ToDateTime(new TimeOnly(23, 59, 59)) - PaymentAdminStore.India : null;

            var id = await payments.RecordAsync(found.UserId, planRow, decimal.Round(amount, 2), method!, reference, paidUtc, untilUtc, notes, Actor, ct);
            userPlans.Forget(found.UserId);   // the member sees the plan's menu straight away

            logger.LogInformation("Payment {PaymentId} recorded by {Actor}: {Member} paid {Amount} for {Plan} by {Method}",
                id, Actor, found.UserName, amount, planRow.Key, method);
            TempData["Notice"] = $"Payment #{id} recorded: {found.UserName} paid {Money(amount)} for {planRow.Name} by {PaymentLabels.Method(method!)}. " +
                                 $"The {planRow.Name} plan is active{(validUntil is { } u ? " until " + u.ToString("dd MMM yyyy", En) : "")}.";
            return RedirectToAction(nameof(Index), new { user = found.UserId });
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not record a payment for {Member}", member);
            return Fail("The payment could not be saved. Check the database connection and that Database\\049_payments_admin.sql has been run.");
        }
    }

    /// <summary>Report for all members or one member: "csv" downloads a file for Excel, "print" opens a printable page.</summary>
    [HttpGet("Report")]
    public async Task<IActionResult> Report(string? format, string? scope, int? user, [FromQuery] PaymentFilter filter, CancellationToken ct)
    {
        filter.UserId = scope == "member" ? user : null;
        filter.Search = null;
        if (scope == "member" && user is null) return Fail("Search for a member and select them first, or choose \"All members\".");

        var member = filter.UserId is { } id ? await payments.GetMemberAsync(id, ct) : null;
        var rows = await payments.ListAsync(filter, 100_000, ct);
        var title = member is null ? "Payments report: all members" : $"Payments report: {member.FullName ?? member.UserName}";
        logger.LogInformation("Payments report ({Format}) generated by {Actor}: {Count} rows, member {UserId}", format, Actor, rows.Count, filter.UserId);

        if (format == "csv")
        {
            var name = $"neetbee-payments-{(member is null ? "all" : member.UserName)}-{DateTime.UtcNow + PaymentAdminStore.India:yyyyMMdd-HHmm}.csv";
            return File(Csv(rows, title, filter), "text/csv; charset=utf-8", name);
        }

        ViewData["Title"] = title;
        return View("~/Views/AdminPayments/Report.cshtml", new PaymentReportViewModel
        {
            Title = title, Member = member, Filter = filter, Payments = rows,
            GeneratedAt = DateTimeOffset.UtcNow.ToOffset(PaymentAdminStore.India), GeneratedBy = Actor
        });
    }

    /// <summary>CSV for Excel: a UTF-8 marker so ₹ and names show correctly, one row per payment, then the totals.</summary>
    private static byte[] Csv(IReadOnlyList<PaymentRow> rows, string title, PaymentFilter filter)
    {
        static string Q(string? v)
        {
            v ??= "";
            // A leading = + - @ would make Excel run it as a formula; prefix it so it stays text.
            if (v.Length > 0 && "=+-@".Contains(v[0])) v = "'" + v;
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
        static string D(DateTime? utc) => utc is { } d ? (d + PaymentAdminStore.India).ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture) : "";

        var sb = new StringBuilder();
        sb.AppendLine(Q(title));
        sb.AppendLine(Q($"Period: {(filter.From?.ToString("dd-MM-yyyy") ?? "start")} to {(filter.To?.ToString("dd-MM-yyyy") ?? "today")}; status: {(string.IsNullOrEmpty(filter.Status) ? "all" : PaymentLabels.Status(filter.Status))}"));
        sb.AppendLine();
        sb.AppendLine("Payment #,Paid on (India),Member,User name,Email,Mobile,Plan,Amount (INR),Method,Status,Reference,Plan valid until,Recorded by,Notes");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",",
                r.Id.ToString(CultureInfo.InvariantCulture), Q(D(r.PaidUtc ?? r.CreatedUtc)), Q(r.FullName ?? r.UserName), Q(r.UserName), Q(r.Email), Q(r.Mobile),
                Q(r.PlanName ?? r.PlanCode ?? r.Description), r.Amount.ToString("0.00", CultureInfo.InvariantCulture), Q(PaymentLabels.Method(r.Method)),
                Q(PaymentLabels.Status(r.Status)), Q(r.Reference), Q(r.PlanExpiresUtc is null ? (r.PlanStartsUtc is null ? "" : "No end date") : D(r.PlanExpiresUtc)),
                Q(r.RecordedBy ?? "Online"), Q(r.Notes ?? r.FailureReason)));
        }
        var paid = rows.Where(r => r.Status == "success").ToList();
        sb.AppendLine();
        sb.AppendLine($"{Q("Total paid")},,,,,,,{paid.Sum(r => r.Amount).ToString("0.00", CultureInfo.InvariantCulture)},{Q($"{paid.Count} payment(s)")}");
        sb.AppendLine($"{Q("Members who paid")},,,,,,,{paid.Select(r => r.UserId).Distinct().Count()}");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static string Money(decimal amount) => "₹" + amount.ToString(amount % 1 == 0 ? "#,##0" : "#,##0.00", En);

    private RedirectToActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }
}
