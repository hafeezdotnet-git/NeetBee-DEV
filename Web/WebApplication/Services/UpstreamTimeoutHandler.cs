namespace iTutor.Web.Services;

/// <summary>
/// Time limit for calls to the other services. HttpClient.Timeout reports a slow service as TaskCanceledException, which
/// looks like the visitor leaving the page; this reports it as <see cref="HttpRequestException"/>, the same as a service
/// that is down, so the callers show their "cannot reach the service" message. The limit covers the response body too.
/// Register it first, with HttpClient.Timeout set to infinite.
/// </summary>
public sealed class UpstreamTimeoutHandler(TimeSpan limit) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(limit);
        HttpResponseMessage? response = null;
        try
        {
            response = await base.SendAsync(request, timer.Token);
            await response.Content.LoadIntoBufferAsync(timer.Token);
            return response;
        }
        catch (Exception ex)
        {
            response?.Dispose();
            if (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
                throw new HttpRequestException($"No answer from {request.RequestUri?.GetLeftPart(UriPartial.Path)} within {limit.TotalSeconds:0} seconds.", ex);
            throw;
        }
    }
}
