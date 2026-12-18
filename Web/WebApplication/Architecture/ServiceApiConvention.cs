using System.Reflection;
using iTutor.AuthenticationService.Controllers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace iTutor.Web.Architecture;

/// <summary>
/// Rules for the service API controllers when the web app hosts them:
/// - protected endpoints accept only an access token (Bearer), never the website's session cookie;
/// - the key-protected admin API is not published, because the admin pages call the business layer directly.
/// </summary>
public sealed class ServiceApiConvention(IReadOnlyCollection<Assembly> apiAssemblies) : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        foreach (var controller in application.Controllers.Where(c => apiAssemblies.Contains(c.ControllerType.Assembly)).ToList())
        {
            if (controller.ControllerType == typeof(AdminUsersController))
            {
                application.Controllers.Remove(controller);
                continue;
            }

            foreach (var action in controller.Actions)
            {
                if (!controller.Attributes.Concat(action.Attributes).OfType<IAuthorizeData>().Any()) continue;

                foreach (var selector in action.Selectors)
                    selector.EndpointMetadata.Add(new AuthorizeAttribute { AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme });
            }
        }
    }
}
