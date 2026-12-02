using System.Net;

namespace Sufficit.Graphics.Tests;

/// <summary>Serves fixed files by path and 404 for anything else, as the viewer's static site would.</summary>
internal sealed class StaticSiteHandler(Dictionary<string, byte[]> files) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(files.TryGetValue(request.RequestUri!.AbsolutePath, out var body)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
}
