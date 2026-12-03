using System.Net;
using System.Text;

namespace Midss.Tests.TestSupport;

/// <summary>
/// <see cref="IHttpClientFactory"/> whose clients never leave the process: every request is
/// recorded and answered with <see cref="ResponseBody"/>.
/// </summary>
internal sealed class RecordingHttpClientFactory : IHttpClientFactory
{
    private readonly RecordingHandler _handler = new();

    public IReadOnlyList<HttpRequestMessage> Requests => _handler.Requests;

    public string ResponseBody
    {
        get => _handler.ResponseBody;
        set => _handler.ResponseBody = value;
    }

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public string ResponseBody { get; set; } = "[]";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
            });
        }
    }
}
