using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace iTutor.Web.Services;

/// <summary>
/// Applies the validation attributes on a request record's constructor parameters. The API does this while reading a
/// request body; in process there is no body, so the same rules are applied here.
/// </summary>
public static class RequestRules
{
    public static bool AreMet<T>(T request) where T : class
    {
        var type = typeof(T);
        var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        foreach (var parameter in constructor.GetParameters())
        {
            var value = type.GetProperty(parameter.Name!)?.GetValue(request);
            if (parameter.GetCustomAttributes<ValidationAttribute>().Any(rule => !rule.IsValid(value)))
                return false;
        }
        return true;
    }
}
