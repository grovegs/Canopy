using System.Net;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class IgnoreTemplatesTests
{
    private sealed class TestHandler : HttpMessageHandler
    {
        private readonly string _missing;

        public TestHandler(string missing)
        {
            _missing = missing;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            return Task.FromResult(path.Contains(_missing, StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage { Content = new StringContent($"rules of {path}\n") });
        }
    }

    [Fact]
    public async Task GetAsync_Engine_JoinsItsTemplateAndTheOnesOfTheSystems()
    {
        using var http = new HttpClient(new TestHandler("nothing"));

        var text = await new IgnoreTemplates(http).GetAsync(["Unity", string.Empty, "Unity"], TestContext.Current.CancellationToken);

        Assert.Equal(
            ["rules of /github/gitignore/main/Unity.gitignore", "rules of /github/gitignore/main/Global/macOS.gitignore", "rules of /github/gitignore/main/Global/Windows.gitignore"],
            text!.Split('\n').Where(static line => line.StartsWith("rules", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task GetAsync_OneIsMissing_IsNull()
    {
        using var http = new HttpClient(new TestHandler("Windows"));

        Assert.Null(await new IgnoreTemplates(http).GetAsync(["Unity"], TestContext.Current.CancellationToken));
    }
}
