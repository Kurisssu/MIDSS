using System.Net;
using System.Text;

namespace Midss.Tests.TestSupport;

/// <summary>
/// <see cref="IHttpClientFactory"/> whose clients never leave the process: every request is
/// recorded and answered by <see cref="Respond"/> when set, otherwise with <see cref="ResponseBody"/>;
/// it fails when <see cref="Unreachable"/> is set.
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

    /// <summary>Optional per-request responder (for example routing on the request path).</summary>
    public Func<HttpRequestMessage, HttpResponseMessage>? Respond
    {
        get => _handler.Respond;
        set => _handler.Respond = value;
    }

    /// <summary>Base address given to created clients (named clients normally get it from DI).</summary>
    public Uri? BaseAddress { get; set; }

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false) { BaseAddress = BaseAddress };

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public string ResponseBody { get; set; } = "[]";

        public bool Unreachable { get; set; }

        public Func<HttpRequestMessage, HttpResponseMessage>? Respond { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (Unreachable)
                throw new HttpRequestException("Connection refused (test).");

            if (Respond is not null)
                return Task.FromResult(Respond(request));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
            });
        }
    }
}
