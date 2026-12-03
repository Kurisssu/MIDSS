using System.Net;
using System.Text;

namespace Midss.Tests.TestSupport;

/// <summary>
/// <see cref="IHttpClientFactory"/> whose clients never leave the process: every request is
/// recorded and answered with <see cref="ResponseBody"/>, or fails when <see cref="Unreachable"/> is set.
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

    public bool Unreachable
    {
        get => _handler.Unreachable;
        set => _handler.Unreachable = value;
    }

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public string ResponseBody { get; set; } = "[]";

        public bool Unreachable { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (Unreachable)
                throw new HttpRequestException("Connection refused (test).");

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
            });
        }
    }
}
