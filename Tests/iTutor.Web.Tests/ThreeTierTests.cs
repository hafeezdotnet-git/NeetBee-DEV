using System.Reflection;
using iTutor.AuthenticationService.Controllers;
using iTutor.AuthenticationService.Models;
using iTutor.Common.Notifications;
using iTutor.PaymentService.Controllers;
using iTutor.Web.Architecture;
using iTutor.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace iTutor.Web.Tests;

public sealed class ThreeTierTests
{
    private static IConfiguration Settings(string signingKey = "0123456789012345678901234567890123456789") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:NeetBee"] = "Server=unused;Database=unused",
            ["Authentication:Jwt:SigningKey"] = signingKey,
            ["Gateway:BaseUrl"] = "http://localhost:5000"
        }).Build();

    [Fact]
    public void Three_tier_uses_the_business_layer_directly()
    {
        var services = new ServiceCollection().AddThreeTierServices(Settings());

        Assert.Equal(typeof(InProcessIdentityClient), Implementation<IIdentityClient>(services));
        Assert.Equal(typeof(InProcessTutorialClient), Implementation<ITutorialClient>(services));
        Assert.Equal(typeof(InProcessEmailDeliveryClient), Implementation<IEmailDeliveryClient>(services));
        Assert.Equal(typeof(InProcessNotificationClient), Implementation<INotificationClient>(services));
    }

    [Fact]
    public void Existing_mode_does_not_register_the_service_business_layers()
    {
        var services = new ServiceCollection().AddRemoteServices(Settings());

        Assert.Contains(services, d => d.ServiceType == typeof(IIdentityClient));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(iTutor.AuthenticationService.Services.IAuthService));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(iTutor.PaymentService.Payments.IPaymentService));
    }

    [Fact]
    public void Three_tier_needs_a_signing_key() =>
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddThreeTierServices(Settings(signingKey: "short")));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Service_controllers_are_published_only_in_three_tier_mode(bool threeTier)
    {
        ApplicationPartManager? parts = null;
        new ServiceCollection().AddControllers()
            .AddApplicationPart(typeof(AuthController).Assembly)
            .UseServiceControllers(threeTier)
            .ConfigureApplicationPartManager(manager => parts = manager);

        var published = parts!.ApplicationParts.OfType<AssemblyPart>().Any(p => p.Assembly == typeof(AuthController).Assembly);
        Assert.Equal(threeTier, published);
    }

    [Fact]
    public void Protected_api_endpoints_accept_only_access_tokens_and_the_admin_api_is_hidden()
    {
        var application = new ApplicationModel();
        var payments = Controller(typeof(PaymentsController), nameof(PaymentsController.History));
        application.Controllers.Add(payments);
        application.Controllers.Add(Controller(typeof(AdminUsersController), nameof(AdminUsersController.Search)));

        new ServiceApiConvention([typeof(PaymentsController).Assembly, typeof(AdminUsersController).Assembly]).Apply(application);

        Assert.Same(payments, Assert.Single(application.Controllers));
        var rule = Assert.Single(payments.Actions.Single().Selectors.Single().EndpointMetadata.OfType<AuthorizeAttribute>());
        Assert.Equal("Bearer", rule.AuthenticationSchemes);
    }

    [Fact]
    public void Request_rules_match_the_api_validation()
    {
        Assert.True(RequestRules.AreMet(new VerifyCodeRequest("a@example.com", "123456")));
        Assert.False(RequestRules.AreMet(new VerifyCodeRequest("a@example.com", "12345")));
        Assert.False(RequestRules.AreMet(new VerifyCodeRequest("not-an-email", "123456")));
    }

    private static Type? Implementation<T>(IServiceCollection services) =>
        services.Single(d => d.ServiceType == typeof(T)).ImplementationType;

    private static ControllerModel Controller(Type type, string method)
    {
        var controller = new ControllerModel(type.GetTypeInfo(), type.GetCustomAttributes(inherit: true));
        var info = type.GetMethod(method)!;
        var action = new ActionModel(info, info.GetCustomAttributes(inherit: true)) { Controller = controller };
        action.Selectors.Add(new SelectorModel());
        controller.Actions.Add(action);
        return controller;
    }
}
