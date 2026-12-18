using iTutor.PaymentService.Configuration;
using iTutor.PaymentService.Data;
using iTutor.PaymentService.Payments;
using Microsoft.EntityFrameworkCore;

namespace iTutor.PaymentService;

/// <summary>Registers the payment logic and its data access. The host also registers INotificationQueue.</summary>
public static class PaymentModule
{
    public static IServiceCollection AddPaymentModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<PaymentDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("NeetBee")));

        // The gateway is chosen by "Payments:Gateway"; only the fake gateway exists today.
        var section = configuration.GetSection(PaymentOptions.SectionName);
        services.Configure<PaymentOptions>(section);
        var payments = section.Get<PaymentOptions>() ?? new PaymentOptions();
        if (!payments.IsFake)
            throw new InvalidOperationException(
                $"Payments:Gateway '{payments.Gateway}' is not implemented. Use 'Fake', or add an IPaymentGateway for it and register it here.");
        services.AddSingleton<IPaymentGateway, FakePaymentGateway>();
        services.AddScoped<IPaymentService, PaymentProcessor>();
        return services;
    }
}
