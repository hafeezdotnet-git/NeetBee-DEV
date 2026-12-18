using iTutor.Common.Notifications;
using iTutor.PaymentService.Configuration;
using iTutor.PaymentService.Data;
using iTutor.PaymentService.Entities;
using iTutor.PaymentService.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace iTutor.PaymentService.Tests;

public sealed class PaymentProcessorTests : IDisposable
{
    private readonly RecordingQueue queue = new();
    private readonly PaymentDbContext db = new(
        new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public PaymentProcessorTests()
    {
        db.Add(new PaymentUser { Id = 1, UserName = "asha", Email = "asha@example.com", IsActive = true });
        db.Add(new PaymentUser { Id = 2, UserName = "locked", Email = "locked@example.com", IsActive = false });
        db.SaveChanges();
    }

    public void Dispose() => db.Dispose();

    private PaymentProcessor Processor(IPaymentGateway? gateway = null) => new(
        db, gateway ?? new FakePaymentGateway(NullLogger<FakePaymentGateway>.Instance), queue,
        Options.Create(new PaymentOptions { MaxAmount = 1000 }), NullLogger<PaymentProcessor>.Instance);

    [Fact]
    public async Task Successful_payment_is_saved_and_notified()
    {
        var result = await Processor().MakeNetBankingPaymentAsync(1, new NetBankingPaymentRequest { Amount = 499, BankCode = "hdfc" }, default);

        Assert.Equal("success", result.Status);
        Assert.Equal("HDFC", result.MethodDetail);
        Assert.NotNull(result.CompletedAt);
        Assert.Equal("success", (await db.PaymentTransactions.SingleAsync()).Status);
        Assert.Equal((NotificationChannel.Email, "asha@example.com", NotificationType.PaymentSuccess), Assert.Single(queue.Sent));
    }

    [Fact]
    public async Task Declined_payment_is_saved_as_failed()
    {
        var result = await Processor().MakeCardPaymentAsync(1,
            new CardPaymentRequest { Amount = 10, CardToken = "tok_fail", Last4 = "1234", Network = "visa" }, default);

        Assert.Equal("failed", result.Status);
        Assert.Equal("VISA ****1234", result.MethodDetail);
        Assert.NotNull(result.FailureReason);
        Assert.Equal(NotificationType.PaymentFailed, Assert.Single(queue.Sent).Type);
    }

    [Fact]
    public async Task Upi_id_is_masked()
    {
        var result = await Processor().MakeUpiPaymentAsync(1, new UpiPaymentRequest { Amount = 10, UpiId = "Ashfaq@okhdfc" }, default);

        Assert.Equal("as***@okhdfc", result.MethodDetail);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1001)]
    [InlineData(2, 10)]
    [InlineData(99, 10)]
    public async Task Bad_amount_or_account_is_rejected_before_anything_is_saved(int userId, int amount)
    {
        await Assert.ThrowsAsync<PaymentRejectedException>(() =>
            Processor().MakeNetBankingPaymentAsync(userId, new NetBankingPaymentRequest { Amount = amount, BankCode = "HDFC" }, default));

        Assert.Empty(await db.PaymentTransactions.ToListAsync());
        Assert.Empty(queue.Sent);
    }

    [Fact]
    public async Task Unreachable_gateway_records_a_failed_payment()
    {
        var result = await Processor(new UnreachableGateway())
            .MakeNetBankingPaymentAsync(1, new NetBankingPaymentRequest { Amount = 10, BankCode = "HDFC" }, default);

        Assert.Equal("failed", result.Status);
        Assert.Contains("could not be reached", result.FailureReason);
    }

    private sealed class RecordingQueue : INotificationQueue
    {
        public List<(NotificationChannel Channel, string Recipient, NotificationType Type)> Sent { get; } = [];

        public void Enqueue(NotificationChannel channel, string recipient, NotificationType type, NotificationData data) =>
            Sent.Add((channel, recipient, type));
    }

    private sealed class UnreachableGateway : IPaymentGateway
    {
        public string Name => "unreachable";

        public Task<GatewayChargeResult> ChargeAsync(GatewayChargeRequest request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("offline");
    }
}
