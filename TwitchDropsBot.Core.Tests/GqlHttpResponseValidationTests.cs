using System.Net;
using System.Text;
using GraphQL;
using GraphQL.Client.Http;
using GraphQL.Client.Serializer.SystemTextJson;
using TwitchDropsBot.Core.Platform.Twitch.Repository;

namespace TwitchDropsBot.Core.Tests;

public class GqlHttpResponseValidationTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _body;

        public StubHandler(HttpStatusCode statusCode, string body)
        {
            _statusCode = statusCode;
            _body = body;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public async Task GraphQLHttpClient_WithSuccessOnlyPredicate_ThrowsOn400GraphQlBody()
    {
        using var httpClient = new HttpClient(new StubHandler(HttpStatusCode.BadRequest,
            "{\"errors\":[{\"message\":\"bad request\"}]}"));
        using var client = new GraphQLHttpClient(new GraphQLHttpClientOptions
        {
            EndPoint = new Uri("https://example.invalid/gql"),
            IsValidResponseToDeserialize = response => response.IsSuccessStatusCode,
        }, new SystemTextJsonSerializer(), httpClient);
        var request = new GraphQLRequest
        {
            OperationName = "Test",
            Query = "query Test { __typename }",
        };

        var exception = await Assert.ThrowsAsync<GraphQLHttpRequestException>(
            () => client.SendQueryAsync<object>(request));

        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.Equal(GqlFailureKind.Fatal, GqlRetryPolicy.Classify(exception.StatusCode));
    }
}
